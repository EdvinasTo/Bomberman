using Bomberman.Server.src.Builder;
using Bomberman.Server.src.Interfaces;
using Bomberman.Server.src.Models;
using Bomberman.Server.src.Patterns.Command;
using Bomberman.Server.src.Patterns.Iterator;
using Bomberman.Server.src.Patterns.Singleton;
using Microsoft.AspNetCore.SignalR;
using System.Net;
using Server.src.Facade;

namespace Bomberman.Server.src.Controllers;

public sealed class GameHub : Hub
{
    private readonly GameFacade _facade;
    private readonly CommandInvoker _invoker;
    private readonly IConfiguration _configuration;

    public GameHub(GameFacade facade, CommandInvoker invoker, IConfiguration configuration)
    {
        _facade = facade;
        _invoker = invoker;
        _configuration = configuration;
    }

    // Arena diagnostics are explicitly opt-in and limited to players on localhost.
    // Never expose save/restore/debug operations to arbitrary remote game clients.
    private bool ArenaDiagnosticsAllowed()
    {
        var remote = Context.GetHttpContext()?.Connection.RemoteIpAddress;
        bool local = remote is not null &&
            (IPAddress.IsLoopback(remote) ||
             (remote.IsIPv4MappedToIPv6 && IPAddress.IsLoopback(remote.MapToIPv4())));
        return _configuration.GetValue<bool>("Arena:EnableLiveDiagnostics") &&
            local && GameManager.Instance.HasPlayerSlot(Context.ConnectionId);
    }

    private Task SendArenaMessage(string message)
    {
        Console.WriteLine("[Arena] " + message);
        return Clients.Caller.SendAsync("ArenaDiagnostics", message);
    }

    private Task SendDiagnosticsDenied() => SendArenaMessage(
        "Arena inspection is available only for local players when EnableLiveDiagnostics=true.");

    // F6: calculate statistics by visiting the current Composite (not a copy).
    public Task InspectArenaStatistics()
    {
        if (!ArenaDiagnosticsAllowed()) return SendDiagnosticsDenied();
        var stats = GameManager.Instance.GetArenaStatistics();
        return Clients.Caller.SendAsync("ArenaStatistics", stats.FloorCount,
            stats.DestructibleCount, stats.IndestructibleCount, stats.GroupCount, stats.TotalCells);
    }

    // F9: validate the actual arena with ArenaValidationVisitor.
    public Task ValidateCurrentArena()
    {
        if (!ArenaDiagnosticsAllowed()) return SendDiagnosticsDenied();
        var errors = GameManager.Instance.GetArenaValidationErrors();
        return SendArenaMessage(errors.Count == 0
            ? "Visitor: VALID arena (0 errors)."
            : $"Visitor: INVALID ({errors.Count} errors). {errors[0]}");
    }

    // F7: save a Memento during regular gameplay.
    public Task SaveArenaCheckpoint()
    {
        if (!ArenaDiagnosticsAllowed()) return SendDiagnosticsDenied();
        var manager = GameManager.Instance;
        try
        {
            manager.SaveArenaCheckpoint();
            return SendArenaMessage($"Memento SAVED. Checkpoints: {manager.ArenaCheckpointCount}.");
        }
        catch (InvalidOperationException ex)
        {
            return SendArenaMessage("Memento save blocked: " + ex.Message);
        }
    }

    // F8: restore on the server and send the new authoritative arena to both clients.
    public async Task RestoreArenaCheckpoint()
    {
        if (!ArenaDiagnosticsAllowed()) { await SendDiagnosticsDenied(); return; }
        var manager = GameManager.Instance;
        string message;
        Task? broadcast = null;
        lock (manager.RoundLock)
        {
            try
            {
                if (!manager.RestoreArenaCheckpoint())
                    message = "Memento: no checkpoint to restore.";
                else
                {
                    broadcast = Clients.All.SendAsync("ArenaSnapshot",
                        manager.Difficulty.ToString(), manager.ArenaWidth,
                        manager.ArenaHeight, manager.ArenaTiles);
                    message = $"Memento RESTORED. Checkpoints left: {manager.ArenaCheckpointCount}.";
                }
            }
            catch (InvalidOperationException ex)
            {
                message = "Memento restore blocked: " + ex.Message;
            }
        }
        if (broadcast is not null) await broadcast;
        await SendArenaMessage(message);
    }

    // F10: optionally remove one destructible wall in the real arena for a 1-player check.
    // Enabled only on local connections through the same diagnostic gate.
    public async Task RemoveOneDestructibleForInspection()
    {
        if (!ArenaDiagnosticsAllowed()) { await SendDiagnosticsDenied(); return; }
        (int X, int Y)? removed;
        var manager = GameManager.Instance;
        try { removed = manager.RemoveOneDestructibleForInspection(); }
        catch (InvalidOperationException ex)
        {
            await SendArenaMessage("Visitor/Memento inspection blocked: " + ex.Message);
            return;
        }
        if (removed is null)
        {
            await SendArenaMessage("No destructible blocks remain to remove.");
            return;
        }
        await Clients.All.SendAsync("BlockDestroyed", removed.Value.X, removed.Value.Y);
        await SendArenaMessage($"Removed one wall at ({removed.Value.X}, {removed.Value.Y}); F8 restores it.");
    }

    public Task Move(int x, int y)
    {
        var playerId = Context.ConnectionId;
        var manager = GameManager.Instance;
        lock (manager.RoundLock)
        {
            if (!manager.CanPlay(playerId)) return Task.CompletedTask;
            var command = new MoveCommand(_facade, playerId, x, y);
            _invoker.Run(playerId, command);
            return SendPositionAsync(playerId, command.Result);
        }
    }

    public Task PlaceBomb()
    {
        var playerId = Context.ConnectionId;
        var manager = GameManager.Instance;
        lock (manager.RoundLock)
        {
            if (manager.CanPlay(playerId))
                _invoker.Run(playerId, new PlaceBombCommand(_facade, playerId));
        }
        return Task.CompletedTask;
    }

    public Task Undo()
    {
        var playerId = Context.ConnectionId;
        var manager = GameManager.Instance;
        lock (manager.RoundLock)
        {
            return manager.CanPlay(playerId) && _invoker.UndoLast(playerId)
                ? SendPositionAsync(playerId, _facade.GetPosition(playerId))
                : Task.CompletedTask;
        }
    }

    public IReadOnlyList<string> GetCommandHistory()
    {
        IGameIterator<ICommand> iterator =
            _invoker.GetHistory(Context.ConnectionId).CreateIterator();
        var history = new List<string>();
        while (iterator.HasNext())
            history.Add(iterator.Next().GetType().Name);
        return history;
    }

    private Task SendPositionAsync(string playerId, PlayerPosition position) =>
        Task.WhenAll(
            Clients.Caller.SendAsync("Position", position.X, position.Y),
            Clients.Others.SendAsync("OtherPlayerPosition", playerId, position.X, position.Y),
            Clients.Caller.SendAsync("PlayerHealth", _facade.GetHealth(playerId)));

    public override async Task OnConnectedAsync()
    {
        var playerId = Context.ConnectionId;
        var choice = Context.GetHttpContext()?.Request.Query["arena"].ToString();
        ArenaDifficulty? difficulty = null;
        if (!string.IsNullOrEmpty(choice))
        {
            if (!Enum.TryParse<ArenaDifficulty>(choice, true, out var selected) || !Enum.IsDefined(selected))
            {
                await RejectConnection("Choose an Easy or Hard arena.");
                return;
            }
            difficulty = selected;
        }

        var messages = new List<Task>();
        string? rejection = null;
        var manager = GameManager.Instance;
        lock (manager.RoundLock)
        {
            if (!manager.TryReservePlayerSlot(playerId, difficulty))
            {
                rejection = manager.RoundFinished
                    ? "The match has ended. Try again after the players leave."
                    : "This game already has two players.";
            }
            else
            {
                var position = _facade.JoinPlayer(playerId);
                int slot = manager.GetPlayerSlot(playerId);
                messages.Add(Clients.Caller.SendAsync("RoundState", manager.RoundState));
                messages.Add(Clients.Caller.SendAsync("ArenaSnapshot", manager.Difficulty.ToString(),
                    manager.ArenaWidth, manager.ArenaHeight, manager.ArenaTiles));
                messages.Add(Clients.Caller.SendAsync("PlayerSlot", slot));
                messages.Add(Clients.Caller.SendAsync("Position", position.X, position.Y));
                messages.Add(Clients.Caller.SendAsync("PlayerHealth", _facade.GetHealth(playerId)));

                foreach (var pair in _facade.GetOtherPlayers(playerId))
                    messages.Add(Clients.Caller.SendAsync("OtherPlayerSpawned",
                        pair.Key, pair.Value.X, pair.Value.Y, manager.GetPlayerSlot(pair.Key)));

                messages.Add(Clients.Others.SendAsync(
                    "OtherPlayerSpawned", playerId, position.X, position.Y, slot));

                foreach (var enemy in _facade.GetEnemies())
                    messages.Add(Clients.Caller.SendAsync(
                        "EnemySpawned", enemy.Id, enemy.X, enemy.Y, enemy.Health));

                foreach (var bomb in manager.GetArmedBombs())
                    messages.Add(Clients.Caller.SendAsync("BombPlaced", bomb.OwnerId, bomb.X, bomb.Y));
            }
        }

        if (rejection != null)
        {
            await RejectConnection(rejection);
            return;
        }

        await Task.WhenAll(messages);
        await base.OnConnectedAsync();
    }

    private async Task RejectConnection(string reason)
    {
        await Clients.Caller.SendAsync("GameFull", reason);
        Context.Abort();
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        var playerId = Context.ConnectionId;
        var manager = GameManager.Instance;
        lock (manager.RoundLock)
        {
            _facade.LeavePlayer(playerId);
            _invoker.Clear(playerId);
        }

        await base.OnDisconnectedAsync(exception);
    }
}

using Bomberman.Server.src.Builder;
using Bomberman.Server.src.Interfaces;
using Bomberman.Server.src.Models;
using Bomberman.Server.src.Patterns.Command;
using Bomberman.Server.src.Patterns.Iterator;
using Bomberman.Server.src.Patterns.Singleton;
using Microsoft.AspNetCore.SignalR;
using Server.src.Facade;

namespace Bomberman.Server.src.Controllers;

public sealed class GameHub : Hub
{
    private readonly GameFacade _facade;
    private readonly CommandInvoker _invoker;

    public GameHub(GameFacade facade, CommandInvoker invoker)
    {
        _facade = facade;
        _invoker = invoker;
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

using Bomberman.Server.src.Controllers;
using Bomberman.Server.src.Interfaces;
using Bomberman.Server.src.Patterns.Singleton;
using Microsoft.AspNetCore.SignalR;
using Server.src.Patterns.Mediator;

namespace Bomberman.Server.src.Services;

public sealed class BombService : IBombService
{
    private readonly IHubContext<GameHub> _hubContext;
    private readonly IPlayerService _playerService;
    private readonly GameManager _gameManager = GameManager.Instance;
    private IGameMediator? _mediator;
    private readonly Dictionary<string, (int X, int Y, object Id)> _runningBombs = new();

    private const int BombDelayMs = 3000;
    private const int ExplosionDurationMs = 500;
    private const int BlastRadius = GameManager.BlockSize;

    public BombService(
        IHubContext<GameHub> hubContext,
        IPlayerService playerService)
    {
        _hubContext = hubContext;
        _playerService = playerService;
    }
    public void SetMediator(IGameMediator m) => _mediator = m;

    public async Task TryPlaceBombAsync(string connectionId)
    {
        if (string.IsNullOrWhiteSpace(connectionId))
            return;

        var bombId = new object();
        try
        {
            int round;
            int bombX;
            int bombY;
            Task placed;
            lock (_gameManager.RoundLock)
            {
                if (!_gameManager.CanPlay(connectionId) ||
                    !_gameManager.TryStartPlayerBomb(connectionId, out var center))
                    return;

                round = _gameManager.RoundNumber;
                (bombX, bombY) = center;
                _runningBombs.Add(connectionId, (bombX, bombY, bombId));
                var recipients = _playerService.GetAllPositions().Select(player => player.Key).ToArray();
                placed = _hubContext.Clients.Clients(recipients)
                    .SendAsync("BombPlaced", connectionId, bombX, bombY);
            }

            await placed;
            await Task.Delay(BombDelayMs);

            var messages = new List<Task>();
            lock (_gameManager.RoundLock)
            {
                if (!_gameManager.IsRoundActive || round != _gameManager.RoundNumber ||
                    !_runningBombs.TryGetValue(connectionId, out var running) || running.Id != bombId)
                    return;

                _gameManager.MarkBombExploded(connectionId);
                var cells = _gameManager.GetBlastCells(bombX, bombY, BlastRadius);
                var blastCenters = cells.Select(cell => new[]
                {
                    cell.X + GameManager.BlockSize / 2,
                    cell.Y + GameManager.BlockSize / 2
                }).ToArray();
                messages.Add(_hubContext.Clients.All.SendAsync(
                    "Exploded", connectionId, bombX, bombY, BlastRadius, blastCenters));

                // Mediator coordinates players, enemies and blocks.
                var explosion = new ExplosionData(bombX, bombY, BlastRadius, connectionId);
                _mediator?.Notify(this, "BombExploded", explosion);

                foreach (var hit in explosion.PlayerHits)
                {
                    var recipient = _hubContext.Clients.Client(hit.PlayerId);
                    messages.Add(recipient.SendAsync("PlayerHealth", hit.Health));
                    if (hit.Health == 0)
                        messages.Add(recipient.SendAsync("PlayerDied"));
                }

                foreach (var hit in explosion.EnemyHits)
                {
                    messages.Add(_hubContext.Clients.All.SendAsync(
                        "EnemyHealth", hit.EnemyId, hit.Health));
                }

                _gameManager.AddScore(connectionId, explosion.BlocksDestroyed,
                    explosion.EnemiesDefeated, explosion.OpponentsDefeated);
                _gameManager.FinishRoundIfDecided(enemiesHaveSpawned: explosion.EnemiesDefeated > 0);
            }

            await Task.WhenAll(messages);
            await Task.Delay(ExplosionDurationMs);

            Task finished;
            lock (_gameManager.RoundLock)
            {
                if (round != _gameManager.RoundNumber) return;
                finished = _hubContext.Clients.All.SendAsync(
                    "ExplosionFinished", connectionId, bombX, bombY);
            }
            await finished;
        }
        finally
        {
            lock (_gameManager.RoundLock)
            {
                if (_runningBombs.TryGetValue(connectionId, out var running) && running.Id == bombId)
                {
                    _runningBombs.Remove(connectionId);
                    _gameManager.FinishPlayerBomb(connectionId);
                }
            }
        }
    }

    public void RemovePlayerBomb(string connectionId)
    {
        lock (_gameManager.RoundLock)
        {
            if (!_runningBombs.Remove(connectionId, out var bomb)) return;
            _gameManager.FinishPlayerBomb(connectionId);
            _ = _hubContext.Clients.All.SendAsync("BombRemoved", connectionId, bomb.X, bomb.Y);
        }
    }
}

using Bomberman.Server.src.Controllers;
using Bomberman.Server.src.Interfaces;
using Bomberman.Server.src.Patterns.Singleton;
using Microsoft.AspNetCore.SignalR;

namespace Bomberman.Server.src.Services;

public sealed class BombService : IBombService
{
    private readonly IHubContext<GameHub> _hubContext;
    private readonly IPlayerService _playerService;
    private readonly GameManager _gameManager = GameManager.Instance;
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

                int opponentsDefeated = 0;
                foreach (var player in _playerService.GetAllPositions())
                {
                    if (!_gameManager.CanPlay(player.Key)) continue;

                    int health = _playerService.ApplyExplosionDamage(
                        player.Key, bombX, bombY, BlastRadius);
                    var recipient = _hubContext.Clients.Client(player.Key);
                    messages.Add(recipient.SendAsync("PlayerHealth", health));
                    if (health == 0)
                    {
                        if (player.Key != connectionId) opponentsDefeated++;
                        messages.Add(recipient.SendAsync("PlayerDied"));
                    }
                }

                int enemiesDefeated = 0;
                foreach (var pair in _gameManager.GetEnemies())
                {
                    var enemy = pair.Value;
                    if (!GameManager.IsInBlast(enemy.Position.X, enemy.Position.Y, cells))
                        continue;

                    enemy.TakeDamage(1);
                    messages.Add(_hubContext.Clients.All.SendAsync(
                        "EnemyHealth", pair.Key, enemy.Health));
                    if (enemy.IsDead && _gameManager.RemoveEnemy(pair.Key))
                        enemiesDefeated++;
                }

                int blocksDestroyed = _gameManager.DestroyBlocksInBlast(bombX, bombY, BlastRadius).Count;
                _gameManager.AddScore(connectionId, blocksDestroyed, enemiesDefeated, opponentsDefeated);
                _gameManager.FinishRoundIfDecided(enemiesHaveSpawned: enemiesDefeated > 0);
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

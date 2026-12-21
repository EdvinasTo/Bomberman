using Bomberman.Server.Blocks.Damage;
using Bomberman.Server.src.Controllers;
using Bomberman.Server.src.Interfaces;
using Bomberman.Server.src.Patterns.FactoryMethod;
using Bomberman.Server.src.Patterns.Prototype;
using Bomberman.Server.src.Patterns.Singleton;
using Bomberman.Server.src.Patterns.Strategy;
using Microsoft.AspNetCore.SignalR;
using Server.src.Patterns.Mediator;

namespace Bomberman.Server.src.Services;

public sealed class EnemyService : BackgroundService
{
    private readonly IHubContext<GameHub> _hubContext;
    private readonly IPlayerService _playerService;
    private readonly GameManager _gameManager = GameManager.Instance;

    private readonly MovementStrategyCreator _patrolCreator = new PatrolCreator();
    private readonly MovementStrategyCreator _randomCreator = new RandomMovementCreator();
    private readonly MovementStrategyCreator _chaseCreator = new ChasePlayerCreator();
    private readonly MovementStrategyCreator _fleeCreator = new FleeFromPlayerCreator();
    private readonly Dictionary<string, IEnemyPrototype> _prototypes = new();
    private readonly Dictionary<string, long> _nextContactHitAt = new();
    private IGameMediator? _mediator;

    private const int ContactDamageCooldownMs = 1000;

    private static readonly GridPosition[] SpawnPositions =
    {
        new(500, 100),
        new(500, 350),
        new(100, 350)
    };

    public EnemyService(
        IHubContext<GameHub> hubContext,
        IPlayerService playerService)
    {
        _hubContext = hubContext;
        _playerService = playerService;
        RegisterPrototype("Patrol", new Enemy(
            new GridPosition(0, 0),
            _patrolCreator,
            new HealthBasedDamage()));
    }

    public void SetMediator(IGameMediator mediator)
        => _mediator = mediator;

    protected override async Task ExecuteAsync(
        CancellationToken stoppingToken)
    {
        int spawnedRound = 0;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var messages = new List<Task>();
                lock (_gameManager.RoundLock)
                {
                    if (_gameManager.IsRoundStarting &&
                        spawnedRound != _gameManager.RoundNumber)
                    {
                        _nextContactHitAt.Clear();
                        SpawnEnemies();
                        spawnedRound = _gameManager.RoundNumber;
                    }

                    if (_gameManager.IsRoundActive)
                    {
                        if (spawnedRound != _gameManager.RoundNumber)
                        {
                            _nextContactHitAt.Clear();
                            SpawnEnemies();
                            spawnedRound = _gameManager.RoundNumber;
                        }
                        UpdateEnemies(messages, stoppingToken);
                        _gameManager.FinishRoundIfDecided(enemiesHaveSpawned: true);
                    }
                }
                await Task.WhenAll(messages);
                await Task.Delay(100, stoppingToken);
            }
            catch (OperationCanceledException)
                when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }

    private void UpdateEnemies(List<Task> messages, CancellationToken stoppingToken)
    {
        var players = _playerService.GetAllPositions();
        long now = Environment.TickCount64;
        foreach (var cooldown in _nextContactHitAt.ToArray())
        {
            if (cooldown.Value <= now) _nextContactHitAt.Remove(cooldown.Key);
        }

        foreach (var pair in _gameManager.GetEnemies())
        {
            var enemy = pair.Value;
            var target = players.MinBy(p =>
                DistanceSquared(enemy.Position.X, enemy.Position.Y, p.Value.X, p.Value.Y));
            double distance = Math.Sqrt(DistanceSquared(
                enemy.Position.X, enemy.Position.Y, target.Value.X, target.Value.Y));

            if (enemy.Health <= 1)
                enemy.SetMovementCreator(_fleeCreator);
            else if (distance <= 180)
                enemy.SetMovementCreator(_chaseCreator);
            else if (distance <= 300)
                enemy.SetMovementCreator(_randomCreator);
            else
                enemy.SetMovementCreator(_patrolCreator);

            enemy.UpdateBehavior();

            Console.WriteLine(
                $"Enemy {pair.Key} | HP: {enemy.Health} | " +
                $"Strategy: {enemy.MovementStrategy.GetType().Name}");

            var previousPosition = enemy.Position;
            var position = enemy.MoveToward(
                new GridPosition(target.Value.X, target.Value.Y), 0, 0, 610, 450);

            if (!_gameManager.CanOccupy(position.X, position.Y))
            {
                enemy.SetPosition(previousPosition);
                position = previousPosition;
            }

            messages.Add(_hubContext.Clients.All.SendAsync(
                "EnemyPosition", pair.Key, position.X, position.Y, stoppingToken));

            foreach (var player in players)
            {
                if (!_gameManager.CanPlay(player.Key) ||
                    _nextContactHitAt.ContainsKey(player.Key) ||
                    !IsTouching(position.X, position.Y, player.Value.X, player.Value.Y))
                    continue;

                int health = _playerService.ApplyDamage(player.Key, 1);
                _nextContactHitAt[player.Key] = Environment.TickCount64 + ContactDamageCooldownMs;
                var recipient = _hubContext.Clients.Client(player.Key);
                messages.Add(recipient.SendAsync("PlayerHealth", health, stoppingToken));
                if (health == 0)
                    messages.Add(recipient.SendAsync("PlayerDied", stoppingToken));
            }
        }
    }

    public void RegisterPrototype(string name, IEnemyPrototype prototype)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(prototype);
        _prototypes[name] = prototype;
    }

    public Enemy SpawnEnemy(string name, int x, int y)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (!_prototypes.TryGetValue(name, out var prototype))
            throw new KeyNotFoundException($"Enemy prototype '{name}' is not registered.");

        var enemy = prototype.Clone();
        enemy.SetPosition(new GridPosition(x, y));
        string id = Guid.NewGuid().ToString();

        if (!_gameManager.TryAddEnemy(id, enemy))
            throw new InvalidOperationException($"Could not add enemy '{id}'.");

        _hubContext.Clients.All.SendAsync(
            "EnemySpawned",
            id,
            enemy.Position.X,
            enemy.Position.Y,
            enemy.Health)
            .GetAwaiter()
            .GetResult();

        return enemy;
    }

    public void SpawnEnemies()
    {
        var occupiedSpawns = new List<(int X, int Y)>();
        foreach (var position in SpawnPositions)
        {
            // Find a safe position in the selected arena; keep enemy spawns distinct.
            var (x, y) = FindFreeSpawn(position.X, position.Y, occupiedSpawns);
            SpawnEnemy("Patrol", x, y);
            occupiedSpawns.Add((x, y));
        }
    }

    private (int X, int Y) FindFreeSpawn(
        int requestedX, int requestedY, IReadOnlyCollection<(int X, int Y)> occupied)
    {
        bool IsSafe(int x, int y) =>
            _gameManager.CanOccupy(x, y) &&
            occupied.All(p => DistanceSquared(x, y, p.X, p.Y) >= 60 * 60) &&
            DistanceSquared(x, y,
                _gameManager.Player1Spawn.X, _gameManager.Player1Spawn.Y) >= 110 * 110 &&
            DistanceSquared(x, y,
                _gameManager.Player2Spawn.X, _gameManager.Player2Spawn.Y) >= 110 * 110;

        if (IsSafe(requestedX, requestedY))
            return (requestedX, requestedY);

        var candidates = new List<(int X, int Y)>();
        for (int y = 60; y < _gameManager.ArenaHeight * 60 - 60; y += 60)
        for (int x = 60; x < _gameManager.ArenaWidth * 60 - 60; x += 60)
            candidates.Add((x + 10, y + 10));

        foreach (var candidate in candidates.OrderBy(p =>
                     DistanceSquared(p.X, p.Y, requestedX, requestedY)))
            if (IsSafe(candidate.X, candidate.Y))
                return candidate;

        throw new InvalidOperationException("Arena has no free enemy spawn cell.");
    }

    public void DamageInRadius(ExplosionData e)
    {
        var cells = _gameManager.GetBlastCells(e.X, e.Y, e.Radius);
        foreach (var pair in _gameManager.GetEnemies())
        {
            var enemy = pair.Value;
            if (!GameManager.IsInBlast(enemy.Position.X, enemy.Position.Y, cells))
                continue;

            enemy.TakeDamage(1);
            e.EnemyHits.Add(new EnemyHit(pair.Key, enemy.Health));
            if (enemy.IsDead && _gameManager.RemoveEnemy(pair.Key))
                e.EnemiesDefeated++;
        }
    }

    private static double DistanceSquared(
        int x1, int y1,
        int x2, int y2)
    {
        double dx = x1 - x2;
        double dy = y1 - y2;

        return dx * dx + dy * dy;
    }

    private static bool IsTouching(
        int enemyX, int enemyY,
        int playerX, int playerY)
    {
        const int entitySize = 30;

        return enemyX < playerX + entitySize
            && enemyX + entitySize > playerX
            && enemyY < playerY + entitySize
            && enemyY + entitySize > playerY;
    }
}

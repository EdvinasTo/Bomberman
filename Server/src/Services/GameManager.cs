
using System.Collections.Concurrent;
using Bomberman.Server.Blocks;
using Bomberman.Server.src.Builder;
using Bomberman.Server.Blocks.Damage;
using Bomberman.Server.src.Models;
using Bomberman.Server.src.Patterns.Strategy;
using Bomberman.Server.src.Patterns.Observer;
using Bomberman.Server.src.Patterns.Iterator;
using Bomberman.Server.src.Patterns.State;
using Bomberman.Server.src.Patterns.Memento;
using Bomberman.Server.src.Patterns.Visitor;

namespace Bomberman.Server.src.Patterns.Singleton;

public sealed class GameManager : IGameSubject
{
    private static volatile GameManager? instance;
    private static readonly object syncRoot = new();

    private readonly ConcurrentDictionary<string, Player> _players = new();
    private readonly ConnectedPlayerCollection _connectedPlayers;
    private readonly ConcurrentDictionary<string, PlayerPosition> _playerPositions = new();
    private readonly ConcurrentDictionary<string, (int X, int Y, bool IsArmed)> _playersWithActiveBombs = new();
    private Arena _arena = null!;
    private readonly ArenaHistory _arenaHistory = new();
    private ConcurrentDictionary<(int X, int Y), Block> _blocks = null!;
    private ArenaDifficulty _difficulty = ArenaDifficulty.Easy;
    private ArenaDifficulty _defaultDifficulty = ArenaDifficulty.Easy;
    private ArenaDifficulty? _pendingDifficulty;
    private readonly ConcurrentDictionary<string, int> _playerSlots = new();
    private readonly GameRoundContext _roundContext = new();
    private readonly ConcurrentDictionary<string, Enemy> _enemies = new();
    private readonly Dictionary<string, (int Blocks, int Enemies, int Opponents)> _scores = new();

    private readonly ConcurrentDictionary<IGameObserver, byte> _observers = new(); // observers

    private int _roundNumber;

    private const int PlayerSize = 30;
    internal const int BlockSize = Arena.TileSize;
    private const int MaxHealth = 3;

    private GameManager()
    {
        _connectedPlayers = new ConnectedPlayerCollection(_players);
        _roundContext.StateChanged += state =>
            notifyObservers(new GameEvent(GameEventType.RoundStateChanged, Id: state.Name));
        ConfigureArena(ArenaDifficulty.Easy);
    }

    public IGameIterator<KeyValuePair<string, Player>> CreateConnectedPlayerIterator() =>
        _connectedPlayers.CreateIterator();

    public ArenaDifficulty Difficulty => _difficulty;
    public int ArenaWidth => _arena.Width;
    public int ArenaHeight => _arena.Height;
    public PlayerPosition Player1Spawn => _arena.Player1Spawn;
    public PlayerPosition Player2Spawn => _arena.Player2Spawn;
    public string ArenaTiles => _arena.ExportTiles();
    internal object RoundLock => syncRoot;
    internal bool RoundFinished => _roundContext.IsFinished;
    internal bool IsRoundStarting => _roundContext.IsStarting;
    internal bool IsRoundActive => !_playerSlots.IsEmpty && _roundContext.AllowsGameplay;
    internal string RoundState => _roundContext.CurrentState.Name;
    internal GameRoundContext RoundContext => _roundContext;
    internal bool HasPlayerSlot(string connectionId) => _playerSlots.ContainsKey(connectionId);
    internal bool HasFreeBomb(string connectionId) => !_playersWithActiveBombs.ContainsKey(connectionId);

    // Called once at server startup, before clients join.
    public void ConfigureArena(ArenaDifficulty difficulty)
    {
        lock (syncRoot)
        {
            if (!_playerPositions.IsEmpty || !_playerSlots.IsEmpty)
                throw new InvalidOperationException("Cannot replace an arena while players are connected.");

            BuildArena(difficulty);
            _defaultDifficulty = difficulty;
        }
    }

    private void BuildArena(ArenaDifficulty difficulty)
    {
        IArenaBuilder builder = difficulty == ArenaDifficulty.Hard
            ? new HardArenaBuilder()
            : new EasyArenaBuilder();
        _arena = new ArenaDirector().Construct(builder);
        _blocks = _arena.Blocks;
        _difficulty = difficulty;
        // Every newly built round starts with a checkpoint of its arena layout.
        _arenaHistory.Clear();
        _arenaHistory.Save(_arena);
    }

    public ArenaStatistics GetArenaStatistics()
    {
        lock (syncRoot)
            return _arena.GetStatistics();
    }

    public IReadOnlyList<string> GetArenaValidationErrors()
    {
        lock (syncRoot)
            return _arena.Validate(); // ArenaValidationVisitor traverses the actual Composite tree.
    }

    public int ArenaCheckpointCount
    {
        get { lock (syncRoot) return _arenaHistory.Count; }
    }

    private void EnsureNoActiveBombsForArenaDiagnostics()
    {
        // BombService and the Hub share RoundLock; this also protects explosions in progress.
        if (!_playersWithActiveBombs.IsEmpty)
            throw new InvalidOperationException("Wait until all bombs and explosions finish.");
    }

    public void SaveArenaCheckpoint()
    {
        lock (syncRoot)
        {
            EnsureNoActiveBombsForArenaDiagnostics();
            _arenaHistory.Save(_arena);
        }
    }

    public bool RestoreArenaCheckpoint()
    {
        lock (syncRoot)
        {
            EnsureNoActiveBombsForArenaDiagnostics();
            // A checkpoint contains blocks/spawn positions, but not live player/enemy state.
            var occupied = _playerPositions.Values
                .Concat(_enemies.Values.Select(enemy =>
                    new PlayerPosition(enemy.Position.X, enemy.Position.Y)))
                .ToArray();
            return _arenaHistory.RestoreLast(_arena, occupied);
        }
    }

    // Optional live inspection with just one connected player (no separate demo executable).
    // Called only by locally authenticated diagnostic hub methods; not part of game rules.
    public (int X, int Y)? RemoveOneDestructibleForInspection()
    {
        lock (syncRoot)
        {
            EnsureNoActiveBombsForArenaDiagnostics();
            foreach (var pair in _blocks.OrderBy(entry => entry.Key.Y)
                         .ThenBy(entry => entry.Key.X))
            {
                if (!pair.Value.IsDestructible) continue;
                if (_blocks.TryRemove(pair.Key, out _))
                    return pair.Key;
            }
            return null;
        }
    }

    public bool TryReservePlayerSlot(string connectionId, ArenaDifficulty? difficulty = null)
    {
        lock (syncRoot)
        {
            if (_playerSlots.ContainsKey(connectionId)) return true;
            if (_playerSlots.Count >= 2 || !_roundContext.AllowsPlayerRegistration) return false;
            if (_playerSlots.IsEmpty)
            {
                _pendingDifficulty = difficulty ?? _defaultDifficulty;
                _scores.Clear();
                _enemies.Clear();
                BuildArena(_pendingDifficulty.Value);
            }

            _playerSlots[connectionId] = _playerSlots.Values.Contains(1) ? 2 : 1;
            _scores.Add(connectionId, default);

            if (_playerSlots.Count == 2)
                StartRound(_pendingDifficulty ?? _defaultDifficulty);

            return true;
        }
    }

    public int GetPlayerSlot(string connectionId)
    {
        if (_playerSlots.TryGetValue(connectionId, out int slot))
            return slot;
        throw new InvalidOperationException("The player must reserve a slot before joining.");
    }

    public static GameManager Instance
    {
        get
        {
            if (instance == null)
            {
                lock (syncRoot)
                {
                    if (instance == null)
                        instance = new GameManager();
                }
            }

            return instance;
        }
    }

    public int RoundNumber => Volatile.Read(ref _roundNumber);

    public int StartNextRound() =>
        Interlocked.Increment(ref _roundNumber);

    public void StartRound(ArenaDifficulty difficulty)
    {
        lock (syncRoot)
        {
            if (_playerSlots.Count != 2)
                throw new InvalidOperationException("A round cannot start until both player slots are reserved.");

            if (_roundContext.IsFinished)
                _roundContext.ReturnToWaiting();
            if (!_roundContext.BeginStarting())
                throw new InvalidOperationException("A round can only start while waiting for players.");

            try
            {
                BuildArena(difficulty);
                _enemies.Clear();
                StartNextRound();
                if (!_roundContext.StartCountdown())
                    throw new InvalidOperationException("The round countdown could not be started.");
            }
            catch
            {
                _roundContext.CancelStarting();
                throw;
            }
        }
    }

    internal bool CanPlay(string connectionId) =>
        IsRoundActive && _players.TryGetValue(connectionId, out var player) && player.IsAlive;

    internal void AddScore(string connectionId, int blocks, int enemies, int opponents)
    {
        if (_scores.TryGetValue(connectionId, out var score))
            _scores[connectionId] =
                (score.Blocks + blocks, score.Enemies + enemies, score.Opponents + opponents);
    }

    internal void FinishRoundIfDecided(bool enemiesHaveSpawned)
    {
        if (!IsRoundActive) return;

        var players = _playerSlots.OrderBy(pair => pair.Value).ToArray();
        var survivors = players.Where(pair => _players[pair.Key].IsAlive).ToArray();
        if (survivors.Length == players.Length &&
            (players.Length > 1 || !enemiesHaveSpawned || !_enemies.IsEmpty))
            return;

        var standings = players.Select(pair =>
        {
            var score = _scores[pair.Key];
            var player = _players[pair.Key];
            return new RoundPlayerResult(pair.Key, pair.Value, player.Health,
                player.IsAlive, score.Blocks, score.Enemies, score.Opponents);
        }).ToArray();
        if (_roundContext.Finish(standings) && _roundContext.FinishedResults is { } results)
            notifyObservers(results);
    }

    private Player GetOrCreatePlayer(string connectionId)
    {
        return _players.GetOrAdd(
            connectionId,
            _ => new Player(new HealthBasedDamage()));
    }

    public PlayerPosition UpdatePlayerPosition(
        string connectionId, int x, int y)
    {
        GetOrCreatePlayer(connectionId);

        var current = GetPlayerPosition(connectionId);

        x = Math.Clamp(x, 0, _arena.Width * BlockSize - PlayerSize);
        y = Math.Clamp(y, 0, _arena.Height * BlockSize - PlayerSize);

        int deltaX = x - current.X;
        int deltaY = y - current.Y;
        int steps = Math.Max(Math.Abs(deltaX), Math.Abs(deltaY));
        int nextX = current.X;
        int nextY = current.Y;

        // Sweep each axis separately so players can slide along an obstacle.
        for (int step = 1; step <= steps; step++)
        {
            int stepX = Math.Sign(current.X + deltaX * step / steps - nextX);
            int stepY = Math.Sign(current.Y + deltaY * step / steps - nextY);
            if (stepX != 0 && CanStep(nextX, nextY, nextX + stepX, nextY))
                nextX += stepX;
            if (stepY != 0 && CanStep(nextX, nextY, nextX, nextY + stepY))
                nextY += stepY;
        }

        var updated = new PlayerPosition(nextX, nextY);
        _playerPositions[connectionId] = updated;
        return updated;
    }

    public PlayerPosition GetPlayerPosition(string connectionId)
    {
        GetOrCreatePlayer(connectionId);

        return _playerPositions.GetOrAdd(
            connectionId,
            _ => GetPlayerSlot(connectionId) == 1
                ? _arena.Player1Spawn
                : _arena.Player2Spawn);
    }

    public IReadOnlyCollection<KeyValuePair<string, PlayerPosition>>
        GetAllPlayerPositions()
    {
        // Ensure every registered position has a Player object.
        foreach (var pair in _playerPositions)
            GetOrCreatePlayer(pair.Key);

        return _playerPositions.ToArray();
    }

    public int GetPlayerHealth(string connectionId)
    {
        return GetOrCreatePlayer(connectionId).Health;
    }

    public int ApplyExplosionDamage(
        string connectionId, int bombX, int bombY, int radius)
    {
        var position = GetPlayerPosition(connectionId);
        if (IsInBlast(position.X, position.Y, GetBlastCells(bombX, bombY, radius)))
            GetOrCreatePlayer(connectionId).TakeDamage(1);

        return GetPlayerHealth(connectionId);
    }

    public int ApplyPlayerDamage(string connectionId, int damage)
    {
        GetOrCreatePlayer(connectionId).TakeDamage(damage);
        return GetPlayerHealth(connectionId);
    }

    public bool TryStartPlayerBomb(string connectionId) =>
        TryStartPlayerBomb(connectionId, out _);

    internal bool TryStartPlayerBomb(string connectionId, out (int X, int Y) center)
    {
        center = default;
        if (!_playerSlots.ContainsKey(connectionId)) return false;

        var position = GetPlayerPosition(connectionId);
        center = (
            (position.X + PlayerSize / 2) / BlockSize * BlockSize + BlockSize / 2,
            (position.Y + PlayerSize / 2) / BlockSize * BlockSize + BlockSize / 2);
        return _playersWithActiveBombs.TryAdd(connectionId, (center.X, center.Y, true));
    }

    internal IEnumerable<(string OwnerId, int X, int Y)> GetArmedBombs()
    {
        foreach (var (ownerId, bomb) in _playersWithActiveBombs)
        {
            if (bomb.IsArmed) yield return (ownerId, bomb.X, bomb.Y);
        }
    }

    internal void MarkBombExploded(string connectionId)
    {
        if (_playersWithActiveBombs.TryGetValue(connectionId, out var bomb))
            _playersWithActiveBombs.TryUpdate(connectionId, (bomb.X, bomb.Y, false), bomb);
    }

    public void FinishPlayerBomb(string connectionId) =>
        _playersWithActiveBombs.TryRemove(connectionId, out _);

    public bool CanOccupy(int x, int y) =>
        _arena.IsWalkable(x, y, PlayerSize);

    private bool CanStep(int fromX, int fromY, int toX, int toY)
    {
        if (!CanOccupy(toX, toY)) return false;

        foreach (var (_, bomb) in _playersWithActiveBombs)
        {
            if (!bomb.IsArmed) continue;

            int tileX = bomb.X - BlockSize / 2;
            int tileY = bomb.Y - BlockSize / 2;
            // A player already overlapping this bomb may keep moving until clear of its tile.
            if (OverlapsTile(toX, toY, tileX, tileY) && !OverlapsTile(fromX, fromY, tileX, tileY))
                return false;
        }

        return true;
    }

    internal IReadOnlyList<(int X, int Y)> GetBlastCells(int bombX, int bombY, int radius)
    {
        int originX = bombX / BlockSize * BlockSize;
        int originY = bombY / BlockSize * BlockSize;
        var cells = new List<(int X, int Y)> { (originX, originY) };
        foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
        {
            for (int distance = BlockSize; distance <= radius; distance += BlockSize)
            {
                int x = originX + dx * distance;
                int y = originY + dy * distance;
                if (x < 0 || y < 0 || x >= ArenaWidth * BlockSize || y >= ArenaHeight * BlockSize)
                    break;

                _blocks.TryGetValue((x, y), out var block);
                if (block is { IsDestructible: false }) break;
                cells.Add((x, y));
                if (block != null) break;
            }
        }
        return cells;
    }

    internal static bool IsInBlast(int x, int y, IReadOnlyList<(int X, int Y)> cells) =>
        cells.Any(cell => OverlapsTile(x, y, cell.X, cell.Y));

    private static bool OverlapsTile(int x, int y, int tileX, int tileY) =>
        x < tileX + BlockSize && x + PlayerSize > tileX &&
        y < tileY + BlockSize && y + PlayerSize > tileY;

    public IReadOnlyCollection<(int X, int Y)> DestroyBlocksInBlast(
        int bombX, int bombY, int radius)
    {
        var destroyed = new List<(int X, int Y)>();

        foreach (var cell in GetBlastCells(bombX, bombY, radius))
        {
            if (!_blocks.TryGetValue(cell, out var block) || !block.IsDestructible) continue;

            block.TakeDamage(1);
            if (block.IsDestroyed && _blocks.TryRemove(cell, out _))
            {
                destroyed.Add(cell);
                notifyObservers(new GameEvent(GameEventType.BlockDestroyed, X: cell.X, Y: cell.Y));
            }
        }

        return destroyed;
    }

    public IReadOnlyCollection<KeyValuePair<string, Enemy>> GetEnemies() =>
        _enemies.ToArray();

    public bool TryAddEnemy(string id, Enemy enemy) =>
        _enemies.TryAdd(id, enemy);

    public bool TryGetEnemy(string id, out Enemy? enemy) =>
        _enemies.TryGetValue(id, out enemy);

    public bool RemoveEnemy(string id)
    {
        bool removed = _enemies.TryRemove(id, out _);
        if (removed) notifyObservers(new GameEvent(GameEventType.EnemyRemoved, id));
        return removed;
    }

    public void RemovePlayer(string connectionId)
    {
        _players.TryRemove(connectionId, out _);
        _playerPositions.TryRemove(connectionId, out _);
        _playersWithActiveBombs.TryRemove(connectionId, out _);
        _scores.Remove(connectionId);
        if (_playerSlots.TryRemove(connectionId, out _))
        {
            notifyObservers(new GameEvent(GameEventType.PlayerLeft, connectionId));

            if (_roundContext.IsStarting && _playerSlots.Count < 2)
            {
                _roundContext.CancelStarting();
                foreach (var enemy in _enemies.ToArray())
                    RemoveEnemy(enemy.Key);
            }
            else if (_playerSlots.IsEmpty)
            {
                if (_roundContext.IsInProgress)
                {
                    _roundContext.Finish(Array.Empty<RoundPlayerResult>());
                    _roundContext.ReturnToWaiting();
                }
                else if (_roundContext.IsFinished)
                    _roundContext.ReturnToWaiting();
            }
        }
    }

    public void subscribe(IGameObserver o)   => _observers.TryAdd(o, 0);
    public void unsubscribe(IGameObserver o) => _observers.TryRemove(o, out _);

    public void notifyObservers(GameEvent e)
    {
        foreach (var o in _observers.Keys)
            o.OnGameEvent(e); // _ =
    }
}

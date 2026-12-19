using System.Collections.Concurrent;
using Bomberman.Server.Blocks;
using Bomberman.Server.src.Models;
using Bomberman.Server.src.Patterns.Iterator;
using Bomberman.Server.src.Patterns.Composite;
using Bomberman.Server.src.Patterns.Visitor;
using Bomberman.Server.src.Patterns.Memento;

namespace Bomberman.Server.src.Builder;

public sealed class Arena : IIterableCollection<ArenaTile>
{
    public const int TileSize = 60;

    public int Width { get; private set; }
    public int Height { get; private set; }
    public PlayerPosition Player1Spawn { get; private set; } = new(80, 80);
    public PlayerPosition Player2Spawn { get; private set; } = new(550, 430);

    // Keep this dictionary as the single source of block state. GameManager keeps a
    // reference to it, and Composite ArenaCell objects read it live.
    public ConcurrentDictionary<(int X, int Y), Block> Blocks { get; } = new();

    private ArenaGroup? _root;

    public IArenaComponent GetRoot() => _root ??
        throw new InvalidOperationException("Arena size must be set first.");

    public int GetCellCount() => GetRoot().GetCellCount();

    public void Accept(IArenaVisitor visitor) => GetRoot().Accept(visitor);

    public ArenaStatistics GetStatistics()
    {
        var visitor = new ArenaStatisticsVisitor();
        Accept(visitor);
        return visitor.GetStatistics();
    }

    public IReadOnlyList<string> Validate()
    {
        var visitor = new ArenaValidationVisitor(this);
        Accept(visitor);
        return visitor.GetErrors();
    }


    public void SetSize(int width, int height)
    {
        if (width < 5 || height < 5)
            throw new ArgumentOutOfRangeException(nameof(width), "Arena is too small.");
        Width = width;
        Height = height;

        // The root owns rows; each row owns its individual cells (Composite).
        _root = new ArenaGroup("Arena");
        for (int row = 0; row < height; row++)
        {
            var group = new ArenaGroup($"Row {row}");
            for (int column = 0; column < width; column++)
                group.Add(new ArenaCell(this, column * TileSize, row * TileSize));
            _root.Add(group);
        }
    }

    public void SetBlock(int x, int y, Block block)
    {
        ArgumentNullException.ThrowIfNull(block);
        if (x % TileSize != 0 || y % TileSize != 0 ||
            x < 0 || y < 0 || x >= Width * TileSize || y >= Height * TileSize)
            throw new ArgumentOutOfRangeException(nameof(x), "Block must occupy a valid grid cell.");
        Blocks[(x, y)] = block;
    }

    public Block? GetBlock(int x, int y) =>
        Blocks.TryGetValue((x, y), out var block) ? block : null;

    public bool RemoveBlock(int x, int y) => Blocks.TryRemove((x, y), out _);

    public void SetPlayerSpawns(PlayerPosition player1, PlayerPosition player2)
    {
        ArgumentNullException.ThrowIfNull(player1);
        ArgumentNullException.ThrowIfNull(player2);
        if (!IsWalkable(player1.X, player1.Y) || !IsWalkable(player2.X, player2.Y))
            throw new InvalidOperationException("A player spawn overlaps a wall.");
        if (Math.Abs(player1.X - player2.X) < 30 && Math.Abs(player1.Y - player2.Y) < 30)
            throw new InvalidOperationException("Player spawn locations must not overlap.");
        Player1Spawn = player1;
        Player2Spawn = player2;
    }

    public bool IsWalkable(int x, int y, int entitySize = 30)
    {
        if (x < 0 || y < 0 || x + entitySize > Width * TileSize ||
            y + entitySize > Height * TileSize) return false;

        foreach (var pair in Blocks)
            if (x < pair.Key.X + TileSize && x + entitySize > pair.Key.X &&
                y < pair.Key.Y + TileSize && y + entitySize > pair.Key.Y)
                return false;

        return true;
    }

    // Originator methods for the Memento pattern.
    public ArenaMemento CreateMemento()
    {
        if (_root is null)
            throw new InvalidOperationException("Cannot save an uninitialized arena.");

        var cells = new List<ArenaCellState>(Width * Height);
        for (int row = 0; row < Height; row++)
        for (int column = 0; column < Width; column++)
        {
            int x = column * TileSize;
            int y = row * TileSize;
            cells.Add(new ArenaCellState(x, y, GetBlock(x, y)));
        }

        return new ArenaMemento(Width, Height, Player1Spawn, Player2Spawn, cells);
    }

    // Check an opaque saved state before changing the live arena.
    // Players/enemies are not saved by this Memento and must not end up inside restored walls.
    public void EnsureRestorationIsSafe(
        ArenaMemento memento, IEnumerable<PlayerPosition> occupiedPositions)
    {
        ArgumentNullException.ThrowIfNull(memento);
        ArgumentNullException.ThrowIfNull(occupiedPositions);
        if (memento.Width != Width || memento.Height != Height)
            throw new InvalidOperationException("Checkpoint dimensions differ from the current arena.");

        const int entitySize = 30;
        var occupied = occupiedPositions.ToArray();
        foreach (var state in memento.GetCellsForRestoration())
        {
            if (state.BlockType == "Floor") continue;
            foreach (var entity in occupied)
            {
                if (entity.X < state.X + TileSize && entity.X + entitySize > state.X &&
                    entity.Y < state.Y + TileSize && entity.Y + entitySize > state.Y)
                    throw new InvalidOperationException(
                        $"A player/enemy stands on a saved wall at ({state.X}, {state.Y}); move away first.");
            }
        }
    }

    public void Restore(ArenaMemento memento)
    {
        ArgumentNullException.ThrowIfNull(memento);
        // IMPORTANT: mutate the existing dictionary, rather than replace it.
        // GameManager._blocks holds the same instance and must see restored cells.
        Blocks.Clear();
        SetSize(memento.Width, memento.Height);
        foreach (var state in memento.GetCellsForRestoration())
        {
            var restoredBlock = state.CreateBlockCopy();
            if (restoredBlock is not null)
                SetBlock(state.X, state.Y, restoredBlock);
        }
        SetPlayerSpawns(memento.Player1Spawn, memento.Player2Spawn);
    }

    public IGameIterator<ArenaTile> CreateIterator() =>
        new ArenaTileIterator(ExportTiles().ToCharArray(), Width);

    public bool IsValidLayout()
    {
        if (Width <= 0 || Height <= 0)
            return false;

        var iterator = CreateIterator();
        int visited = 0;
        while (iterator.HasNext())
        {
            var tile = iterator.Next();
            var block = GetBlock(tile.X, tile.Y);
            char expectedKind = block == null ? '.' : block.IsDestructible ? '+' : '#';
            if (tile.Row * Width + tile.Column != visited++ ||
                tile.Kind is not ('.' or '#' or '+') ||
                tile.Kind != expectedKind ||
                tile.IsObstacle != (block != null))
                return false;
        }

        return visited == Width * Height &&
               IsWalkable(Player1Spawn.X, Player1Spawn.Y) &&
               IsWalkable(Player2Spawn.X, Player2Spawn.Y);
    }

    // One character per cell, row-major; # = solid, + = destructible, . = floor.
    // SignalR transports the string as JSON, so both clients receive the exact same layout.
    public string ExportTiles()
    {
        var tiles = new char[Width * Height];
        Array.Fill(tiles, '.');
        foreach (var pair in Blocks)
        {
            int column = pair.Key.X / TileSize;
            int row = pair.Key.Y / TileSize;
            tiles[row * Width + column] = pair.Value.IsDestructible ? '+' : '#';
        }
        return new string(tiles);
    }
}

using Bomberman.Server.Blocks;
using Bomberman.Server.Blocks.Damage;
using Bomberman.Server.src.Models;

namespace Bomberman.Server.src.Builder;

public abstract class ArenaBuilderBase : IArenaBuilder
{
    private const int ArenaWidth = 11;
    private const int ArenaHeight = 9;

    private Arena _arena = new();

    public Arena BuildArena()
    {
        ResetArena();
        SetArenaDimensions();
        AddOuterWalls();
        AddInnerWalls();
        AddDestructibleBlocks();
        SetPlayerSpawnPositions();
        if (!_arena.IsValidLayout())
            throw new InvalidOperationException("The generated arena layout is invalid.");

        // Visitor checks the completed Composite structure and gameplay constraints.
        var errors = _arena.Validate();
        if (errors.Count != 0)
            throw new InvalidOperationException("Arena validation failed: " +
                string.Join("; ", errors));
        return _arena;
    }

    protected abstract void AddInnerWalls();

    protected abstract void AddDestructibleBlocks();

    private void ResetArena() => _arena = new Arena();

    private void SetArenaDimensions() => _arena.SetSize(ArenaWidth, ArenaHeight);

    private void AddOuterWalls()
    {
        for (int x = 0; x < _arena.Width; x++)
        {
            _arena.SetBlock(x * Arena.TileSize, 0, new IndestructibleBlock());
            _arena.SetBlock(x * Arena.TileSize, (_arena.Height - 1) * Arena.TileSize,
                new IndestructibleBlock());
        }

        for (int y = 1; y < _arena.Height - 1; y++)
        {
            _arena.SetBlock(0, y * Arena.TileSize, new IndestructibleBlock());
            _arena.SetBlock((_arena.Width - 1) * Arena.TileSize, y * Arena.TileSize,
                new IndestructibleBlock());
        }
    }

    private void SetPlayerSpawnPositions() =>
        _arena.SetPlayerSpawns(new PlayerPosition(80, 80), new PlayerPosition(550, 430));

    protected void AddIndestructibleBlocks(IEnumerable<(int X, int Y)> positions)
    {
        foreach (var (x, y) in positions)
            _arena.SetBlock(x, y, new IndestructibleBlock());
    }

    protected void AddOneHitDestructibleBlocks(IEnumerable<(int X, int Y)> positions)
    {
        foreach (var (x, y) in positions)
            _arena.SetBlock(x, y, new DestructibleBlock(new OneHitDamage()));
    }
}

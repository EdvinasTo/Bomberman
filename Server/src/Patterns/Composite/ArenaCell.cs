using Bomberman.Server.Blocks;
using Bomberman.Server.src.Builder;
using Bomberman.Server.src.Patterns.Visitor;

namespace Bomberman.Server.src.Patterns.Composite;

// Leaf. The arena's existing Blocks dictionary remains the sole source of block state.
// This object is a live view of that state, not a second copy of the block.
public sealed class ArenaCell : IArenaComponent
{
    private readonly Arena _arena;

    public int X { get; }
    public int Y { get; }

    public ArenaCell(Arena arena, int x, int y)
    {
        _arena = arena ?? throw new ArgumentNullException(nameof(arena));
        X = x;
        Y = y;
    }

    public Block? GetBlock() => _arena.GetBlock(X, Y);

    public void SetBlock(Block block) => _arena.SetBlock(X, Y, block);

    public bool IsWalkable() => GetBlock() is null;

    public int GetCellCount() => 1;

    public void Accept(IArenaVisitor visitor)
    {
        ArgumentNullException.ThrowIfNull(visitor);
        visitor.Visit(this);
    }
}

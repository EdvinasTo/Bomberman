using Bomberman.Server.Blocks;

namespace Bomberman.Server.src.Patterns.Memento;

// Immutable snapshot data of one arena tile. No mutable Block instance is exposed.
public sealed class ArenaCellState
{
    private readonly Block? _savedBlock;

    public int X { get; }
    public int Y { get; }
    public string BlockType { get; }
    public int Health { get; }

    internal ArenaCellState(int x, int y, Block? block)
    {
        X = x;
        Y = y;
        _savedBlock = block?.DeepClone();
        BlockType = block is null ? "Floor" :
            block.IsDestructible ? "Destructible" : "Indestructible";
        Health = block?.Health ?? 0;
    }

    // Each restoration gets its own fresh copy, even if a checkpoint is reused.
    internal Block? CreateBlockCopy() => _savedBlock?.DeepClone();
}

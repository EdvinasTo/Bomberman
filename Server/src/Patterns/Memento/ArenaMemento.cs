using Bomberman.Server.src.Models;

namespace Bomberman.Server.src.Patterns.Memento;

// Captured state of an Arena. Only Arena can construct it and reconstruct its blocks.
public sealed class ArenaMemento
{
    private readonly IReadOnlyList<ArenaCellState> _cells;

    public int Width { get; }
    public int Height { get; }
    public PlayerPosition Player1Spawn { get; }
    public PlayerPosition Player2Spawn { get; }

    internal ArenaMemento(int width, int height, PlayerPosition player1Spawn,
        PlayerPosition player2Spawn, IEnumerable<ArenaCellState> cells)
    {
        Width = width;
        Height = height;
        Player1Spawn = player1Spawn;
        Player2Spawn = player2Spawn;
        var copied = cells.ToArray();
        if (copied.Length != width * height)
            throw new ArgumentException("A checkpoint must contain every arena cell.", nameof(cells));
        _cells = Array.AsReadOnly(copied);
    }

    internal IReadOnlyList<ArenaCellState> GetCellsForRestoration() => _cells;
}

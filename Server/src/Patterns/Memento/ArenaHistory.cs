using Bomberman.Server.src.Builder;

namespace Bomberman.Server.src.Patterns.Memento;

// Caretaker only stores opaque checkpoints; Arena handles all state capture and restoration.
public sealed class ArenaHistory
{
    private readonly Stack<ArenaMemento> _history = new();

    public int Count => _history.Count;

    public void Save(Arena arena)
    {
        ArgumentNullException.ThrowIfNull(arena);
        _history.Push(arena.CreateMemento());
    }

    public bool RestoreLast(Arena arena) =>
        RestoreLast(arena, Array.Empty<Bomberman.Server.src.Models.PlayerPosition>());

    public bool RestoreLast(Arena arena,
        IEnumerable<Bomberman.Server.src.Models.PlayerPosition> occupiedPositions)
    {
        ArgumentNullException.ThrowIfNull(arena);
        ArgumentNullException.ThrowIfNull(occupiedPositions);
        if (_history.Count == 0) return false;

        var checkpoint = _history.Peek();
        arena.EnsureRestorationIsSafe(checkpoint, occupiedPositions);
        arena.Restore(checkpoint);
        _history.Pop();  // Do not lose the saved state if validation/restoration fails.
        return true;
    }

    public bool HasCheckpoints() => _history.Count > 0;

    public void Clear() => _history.Clear();
}

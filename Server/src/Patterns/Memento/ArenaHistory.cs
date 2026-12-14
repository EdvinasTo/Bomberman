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

    public bool RestoreLast(Arena arena)
    {
        ArgumentNullException.ThrowIfNull(arena);
        if (_history.Count == 0) return false;

        arena.Restore(_history.Peek());
        _history.Pop();
        return true;
    }

    public bool HasCheckpoints() => _history.Count > 0;

    public void Clear() => _history.Clear();
}

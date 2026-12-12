using Bomberman.Server.src.Interfaces;

namespace Bomberman.Server.src.Patterns.Iterator;

public sealed class CommandHistoryIterator : IGameIterator<ICommand>
{
    private readonly ICommand[] _snapshot;
    private int _index;

    public CommandHistoryIterator(ICommand[] snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        _snapshot = (ICommand[])snapshot.Clone();
    }

    public bool HasNext() => _index < _snapshot.Length;

    public ICommand Next()
    {
        if (!HasNext())
            throw new InvalidOperationException("There are no more commands to iterate.");

        return _snapshot[_index++];
    }

    public void Reset() => _index = 0;
}

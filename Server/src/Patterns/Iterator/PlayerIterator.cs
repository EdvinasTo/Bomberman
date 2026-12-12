using Bomberman.Server.src.Models;

namespace Bomberman.Server.src.Patterns.Iterator;

public sealed class PlayerIterator : IGameIterator<KeyValuePair<string, Player>>
{
    private readonly KeyValuePair<string, Player>[] _snapshot;
    private int _index;

    public PlayerIterator(KeyValuePair<string, Player>[] snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        _snapshot = (KeyValuePair<string, Player>[])snapshot.Clone();
    }

    public bool HasNext() => _index < _snapshot.Length;

    public KeyValuePair<string, Player> Next()
    {
        if (!HasNext())
            throw new InvalidOperationException("There are no more players to iterate.");

        return _snapshot[_index++];
    }

    public void Reset() => _index = 0;
}

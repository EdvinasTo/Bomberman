using System.Collections.Concurrent;
using Bomberman.Server.src.Models;

namespace Bomberman.Server.src.Patterns.Iterator;

public sealed class ConnectedPlayerCollection : IIterableCollection<KeyValuePair<string, Player>>
{
    private readonly ConcurrentDictionary<string, Player> _players;

    public ConnectedPlayerCollection(ConcurrentDictionary<string, Player> players)
    {
        _players = players ?? throw new ArgumentNullException(nameof(players));
    }

    // Each iterator sees a point-in-time dictionary snapshot; later joins and leaves
    // do not change an iteration already in progress. Player objects are references,
    // so their mutable state (such as health) is not deep-copied.
    public IGameIterator<KeyValuePair<string, Player>> CreateIterator() =>
        new PlayerIterator(_players.ToArray());
}

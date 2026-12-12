using Bomberman.Server.src.Interfaces;
using Bomberman.Server.src.Patterns.Command;

namespace Bomberman.Server.src.Patterns.Iterator;

public sealed class CommandHistoryCollection : IIterableCollection<ICommand>
{
    private readonly CommandInvoker _invoker;
    private readonly string _playerId;

    public CommandHistoryCollection(CommandInvoker invoker, string playerId)
    {
        _invoker = invoker ?? throw new ArgumentNullException(nameof(invoker));
        _playerId = playerId ?? throw new ArgumentNullException(nameof(playerId));
    }

    // The iterator snapshots the player's stack while holding the same lock used
    // by Run and UndoLast. Stack.ToArray preserves LIFO order without popping items.
    public IGameIterator<ICommand> CreateIterator() =>
        _invoker.CreateHistoryIterator(_playerId);
}

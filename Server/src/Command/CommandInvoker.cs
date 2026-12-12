using System.Collections.Concurrent;
using Bomberman.Server.src.Interfaces;
using Bomberman.Server.src.Patterns.Iterator;

namespace Bomberman.Server.src.Patterns.Command;

public class CommandInvoker
{
    private readonly ConcurrentDictionary<string, Stack<ICommand>> _history = new();

    public void Run(string playerId, ICommand command)
    {
        command.Execute();

        var stack = _history.GetOrAdd(playerId, _ => new Stack<ICommand>());
        lock (stack) { stack.Push(command); }
    }

    public bool UndoLast(string playerId)
    {
        if (!_history.TryGetValue(playerId, out var stack)) return false;

        ICommand command;
        lock (stack)
        {
            if (stack.Count == 0) return false;
            command = stack.Pop();
        }

        command.Undo();
        return true;
    }

    public IIterableCollection<ICommand> GetHistory(string playerId) =>
        new CommandHistoryCollection(this, playerId);

    internal IGameIterator<ICommand> CreateHistoryIterator(string playerId)
    {
        if (!_history.TryGetValue(playerId, out var stack))
            return new CommandHistoryIterator(Array.Empty<ICommand>());

        // Stack.ToArray returns newest-first (LIFO) order. Locking the same stack
        // used by Run and UndoLast makes this a safe, non-destructive snapshot.
        lock (stack)
            return new CommandHistoryIterator(stack.ToArray());
    }

    public void Clear(string playerId) => _history.TryRemove(playerId, out _);
}

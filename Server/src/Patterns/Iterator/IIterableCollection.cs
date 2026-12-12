namespace Bomberman.Server.src.Patterns.Iterator;

public interface IIterableCollection<T>
{
    IGameIterator<T> CreateIterator();
}

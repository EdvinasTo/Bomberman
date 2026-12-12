namespace Bomberman.Server.src.Patterns.Iterator;

public interface IGameIterator<out T>
{
    bool HasNext();
    T Next();
    void Reset();
}

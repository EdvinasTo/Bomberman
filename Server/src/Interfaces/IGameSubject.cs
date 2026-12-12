namespace Bomberman.Server.src.Patterns.Observer;

public enum GameEventType { BlockDestroyed, EnemyRemoved, PlayerLeft, MatchResults, RoundStateChanged }

public record GameEvent(GameEventType Type, string? Id = null, int X = 0, int Y = 0,
    int WinnerSlot = 0,
    (string PlayerId, int Slot, int Health, int Blocks, int Enemies, int Opponents)[]? Results = null);

public interface IGameSubject {
    void subscribe(IGameObserver o);
    void unsubscribe(IGameObserver o);
    void notifyObservers(GameEvent e);
}

public interface IGameObserver
{
    Task OnGameEvent(GameEvent e);   // bomberman.sound.GameEvent
}

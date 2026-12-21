namespace Server.src.Patterns.Mediator;

public interface IGameMediator
{
    void Notify(object sender, string eventName, object data);
}

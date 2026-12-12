namespace Bomberman.Server.src.Patterns.State;

public interface IGameRoundState
{
    string Name { get; }
    bool AllowsPlayerRegistration { get; }
    bool AllowsGameplay { get; }
    bool IsFinished { get; }
}

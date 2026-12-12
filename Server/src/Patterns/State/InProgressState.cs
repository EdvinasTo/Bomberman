namespace Bomberman.Server.src.Patterns.State;

public sealed class InProgressState : IGameRoundState
{
    public string Name => "InProgress";
    public bool AllowsPlayerRegistration => true;
    public bool AllowsGameplay => true;
    public bool IsFinished => false;
}

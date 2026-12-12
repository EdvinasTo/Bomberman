namespace Bomberman.Server.src.Patterns.State;

public sealed class WaitingForPlayersState : IGameRoundState
{
    public string Name => "WaitingForPlayers";
    public bool AllowsPlayerRegistration => true;
    public bool AllowsGameplay => false;
    public bool IsFinished => false;
}

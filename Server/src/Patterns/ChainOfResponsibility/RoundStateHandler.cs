using Bomberman.Server.src.Patterns.State;

namespace Server.src.Patterns.ChainOfResponsibility;

public class RoundStateHandler : ActionHandler
{
    private readonly GameRoundContext _round;
    public RoundStateHandler(GameRoundContext round) => _round = round;

    protected override bool Check(ActionContext ctx) =>
        _round.AllowsGameplay;
}

using Bomberman.Server.src.Patterns.Singleton;

namespace Server.src.Patterns.ChainOfResponsibility;

public class BombAvailableHandler : ActionHandler
{
    private readonly GameManager _game;
    public BombAvailableHandler(GameManager game) => _game = game;

    protected override bool Check(ActionContext ctx) =>
        _game.HasFreeBomb(ctx.PlayerId);
}

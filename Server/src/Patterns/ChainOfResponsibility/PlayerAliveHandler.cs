using Bomberman.Server.src.Patterns.Singleton;

namespace Server.src.Patterns.ChainOfResponsibility;

public class PlayerAliveHandler : ActionHandler
{
    private readonly GameManager _game;
    public PlayerAliveHandler(GameManager game) => _game = game;

    protected override bool Check(ActionContext ctx) =>
        _game.GetPlayerHealth(ctx.PlayerId) > 0;
}

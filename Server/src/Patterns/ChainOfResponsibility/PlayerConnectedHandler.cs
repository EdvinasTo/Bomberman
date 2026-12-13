using Bomberman.Server.src.Patterns.Singleton;

namespace Server.src.Patterns.ChainOfResponsibility;

public class PlayerConnectedHandler : ActionHandler
{
    private readonly GameManager _game;
    public PlayerConnectedHandler(GameManager game) => _game = game;

    protected override bool Check(ActionContext ctx) =>
        _game.HasPlayerSlot(ctx.PlayerId);
}

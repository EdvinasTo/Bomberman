namespace Server.src.Patterns.Interpreter;

public class PlayersExpression : IExpression
{
    public string Interpret(ConsoleContext context) =>
        $"Players connected: {context.Players.GetAllPositions().Count}";
}

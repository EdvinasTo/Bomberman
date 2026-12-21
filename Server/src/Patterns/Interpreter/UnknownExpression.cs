namespace Server.src.Patterns.Interpreter;

public class UnknownExpression : IExpression
{
    private readonly string _text;
    public UnknownExpression(string text) => _text = text;

    public string Interpret(ConsoleContext context) =>
        $"Unknown command '{_text}'. Commands: players, enemies, spawn <x> <y> (join with ;)";
}

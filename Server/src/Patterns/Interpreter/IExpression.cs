namespace Server.src.Patterns.Interpreter;

public interface IExpression
{
    string Interpret(ConsoleContext context);
}

namespace Server.src.Patterns.Interpreter;

public class SequenceExpression : IExpression
{
    private readonly IExpression _left;
    private readonly IExpression _right;

    public SequenceExpression(IExpression left, IExpression right)
    {
        _left = left;
        _right = right;
    }

    public string Interpret(ConsoleContext context) =>
        _left.Interpret(context) + Environment.NewLine + _right.Interpret(context);
}

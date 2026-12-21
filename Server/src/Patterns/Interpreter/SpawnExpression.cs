namespace Server.src.Patterns.Interpreter;

public class SpawnExpression : IExpression
{
    private readonly int _x;
    private readonly int _y;

    public SpawnExpression(int x, int y)
    {
        _x = x;
        _y = y;
    }

    public string Interpret(ConsoleContext context)
    {
        lock (context.Game.RoundLock)
        {
            context.Enemies.SpawnEnemy("Patrol", _x, _y);
        }
        return $"Spawned Patrol enemy at ({_x}, {_y})";
    }
}
namespace Server.src.Patterns.Interpreter
{
    public class EnemiesExpression : IExpression
    {
        public string Interpret(ConsoleContext context) =>
            $"Enemies alive: {context.Game.GetEnemies().Count()}";
    }
}

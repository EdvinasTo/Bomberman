namespace Server.src.Patterns.Interpreter
{
    public static class CommandParser
    {
        public static IExpression Parse(string line)
        {
            IExpression? result = null;
            var parts = line.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            foreach (var part in parts)
            {
                var expression = ParseSingle(part);
                result = result == null ? expression : new SequenceExpression(result, expression);
            }
            return result ?? new UnknownExpression(line);
        }

        private static IExpression ParseSingle(string text)
        {
            var tokens = text.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            switch (tokens[0].ToLowerInvariant())
            {
                case "players":
                    return new PlayersExpression();
                case "enemies":
                    return new EnemiesExpression();
                case "spawn" when tokens.Length == 3 &&
                                  int.TryParse(tokens[1], out var x) &&
                                  int.TryParse(tokens[2], out var y):
                    return new SpawnExpression(x, y);
                default:
                    return new UnknownExpression(text);
            }
        }
    }
}

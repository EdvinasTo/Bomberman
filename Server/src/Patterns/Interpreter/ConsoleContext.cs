using Bomberman.Server.src.Interfaces;
using Bomberman.Server.src.Patterns.Singleton;
using Bomberman.Server.src.Services;

namespace Server.src.Patterns.Interpreter;

public class ConsoleContext
{
    public IPlayerService Players { get; }
    public EnemyService Enemies { get; }
    public GameManager Game { get; } = GameManager.Instance;

    public ConsoleContext(IPlayerService players, EnemyService enemies)
    {
        Players = players;
        Enemies = enemies;
    }
}

using Bomberman.Server.src.Interfaces;
using Bomberman.Server.src.Services;
using Server.src.Patterns.Interpreter;

namespace Bomberman.Server.src.Services;

public sealed class ConsoleCommandService : BackgroundService
{
    private readonly ConsoleContext _context;

    public ConsoleCommandService(IPlayerService players, EnemyService enemies)
    {
        _context = new ConsoleContext(players, enemies);
    }

    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        Task.Run(() =>
        {
            Console.WriteLine("Console commands: players, enemies, spawn <x> <y> (join with ;)");
            while (!stoppingToken.IsCancellationRequested)
            {
                var line = Console.ReadLine();
                if (line is null) break;
                if (string.IsNullOrWhiteSpace(line)) continue;

                try
                {
                    Console.WriteLine(CommandParser.Parse(line).Interpret(_context));
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Error: {ex.Message}");
                }
            }
        }, stoppingToken);
}
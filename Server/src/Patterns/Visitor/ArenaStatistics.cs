namespace Bomberman.Server.src.Patterns.Visitor;

public sealed record ArenaStatistics(
    int FloorCount,
    int DestructibleCount,
    int IndestructibleCount,
    int GroupCount)
{
    public int TotalCells => FloorCount + DestructibleCount + IndestructibleCount;
}

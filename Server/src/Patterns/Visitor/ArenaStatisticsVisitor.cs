using Bomberman.Server.src.Patterns.Composite;

namespace Bomberman.Server.src.Patterns.Visitor;

// Visits the same composite structure as validation, but calculates different information.
public sealed class ArenaStatisticsVisitor : IArenaVisitor
{
    private int _floorCount;
    private int _destructibleCount;
    private int _indestructibleCount;
    private int _groupCount;

    public void Visit(ArenaGroup group) => _groupCount++;

    public void Visit(ArenaCell cell)
    {
        var block = cell.GetBlock();
        if (block is null)
            _floorCount++;
        else if (block.IsDestructible)
            _destructibleCount++;
        else
            _indestructibleCount++;
    }

    public ArenaStatistics GetStatistics() => new(
        _floorCount, _destructibleCount, _indestructibleCount, _groupCount);
}

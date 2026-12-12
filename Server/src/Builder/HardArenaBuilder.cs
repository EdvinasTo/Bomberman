namespace Bomberman.Server.src.Builder;

public sealed class HardArenaBuilder : ArenaBuilderBase
{
    protected override void AddInnerWalls() =>
        AddIndestructibleBlocks(new[]
        {
            (120, 120), (240, 120), (360, 120), (480, 120),
            (120, 240), (240, 240), (360, 240), (480, 240),
            (120, 360), (240, 360), (360, 360), (480, 360)
        });

    protected override void AddDestructibleBlocks() =>
        AddOneHitDestructibleBlocks(new[]
        {
            (180, 60), (300, 60), (420, 60), (540, 60),
            (60, 180), (180, 180), (300, 180), (420, 180), (540, 180),
            (60, 300), (180, 300), (300, 300), (420, 300), (540, 300),
            (180, 420), (300, 420), (420, 420)
        });
}

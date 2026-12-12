namespace Bomberman.Server.src.Builder;

public sealed class EasyArenaBuilder : ArenaBuilderBase
{
    protected override void AddInnerWalls() =>
        AddIndestructibleBlocks(new[] { (300, 180) });

    protected override void AddDestructibleBlocks() =>
        AddOneHitDestructibleBlocks(new[]
        {
            (180, 120), (240, 120), (360, 120), (420, 180),
            (180, 240), (300, 300), (420, 300)
        });
}

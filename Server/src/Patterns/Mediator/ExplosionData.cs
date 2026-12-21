namespace Server.src.Patterns.Mediator;

public class ExplosionData
{
    // input
    public int X { get; }
    public int Y { get; }
    public int Radius { get; }
    public string OwnerId { get; }

    // output, filled in by the mediator
    public List<PlayerHit> PlayerHits { get; } = new();
    public List<EnemyHit> EnemyHits { get; } = new();
    public int OpponentsDefeated { get; set; }
    public int EnemiesDefeated { get; set; }
    public int BlocksDestroyed { get; set; }

    public ExplosionData(int x, int y, int radius, string ownerId)
    {
        X = x;
        Y = y;
        Radius = radius;
        OwnerId = ownerId;
    }
}
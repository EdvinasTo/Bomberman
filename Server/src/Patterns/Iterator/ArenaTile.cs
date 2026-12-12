using Bomberman.Server.src.Builder;

namespace Bomberman.Server.src.Patterns.Iterator;

public readonly record struct ArenaTile(int Row, int Column, char Kind)
{
    public int X => Column * Arena.TileSize;
    public int Y => Row * Arena.TileSize;
    public bool IsObstacle => Kind is '#' or '+';
}

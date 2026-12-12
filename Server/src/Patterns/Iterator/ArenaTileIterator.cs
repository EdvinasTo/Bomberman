namespace Bomberman.Server.src.Patterns.Iterator;

public sealed class ArenaTileIterator : IGameIterator<ArenaTile>
{
    private readonly char[] _tiles;
    private readonly int _width;
    private int _index;

    public ArenaTileIterator(char[] tiles, int width)
    {
        ArgumentNullException.ThrowIfNull(tiles);
        if (width <= 0)
            throw new ArgumentOutOfRangeException(nameof(width));
        if (tiles.Length % width != 0)
            throw new ArgumentException("Tile data must contain complete rows.", nameof(tiles));

        _tiles = (char[])tiles.Clone();
        _width = width;
    }

    public bool HasNext() => _index < _tiles.Length;

    public ArenaTile Next()
    {
        if (!HasNext())
            throw new InvalidOperationException("There are no more arena tiles to iterate.");

        int position = _index++;
        return new ArenaTile(position / _width, position % _width, _tiles[position]);
    }

    public void Reset() => _index = 0;
}

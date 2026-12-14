using Bomberman.Server.src.Builder;
using Bomberman.Server.src.Patterns.Composite;

namespace Bomberman.Server.src.Patterns.Visitor;

// Validates the actual Composite tree AND the arena data that it exposes.
// Use a fresh instance for each validation so every cell is visited once.
public sealed class ArenaValidationVisitor : IArenaVisitor
{
    private readonly Arena _arena;
    private readonly HashSet<(int X, int Y)> _visited = new();
    private readonly List<string> _errors = new();
    private bool _finished;

    public ArenaValidationVisitor(Arena arena) =>
        _arena = arena ?? throw new ArgumentNullException(nameof(arena));

    public void Visit(ArenaGroup group)
    {
        if (_finished)
            throw new InvalidOperationException("Use a new visitor for a new traversal.");
        if (group.GetChildren().Count == 0)
            _errors.Add($"Empty arena group: {group.Name}.");
    }

    public void Visit(ArenaCell cell)
    {
        if (_finished)
            throw new InvalidOperationException("Use a new visitor for a new traversal.");

        if (cell.X % Arena.TileSize != 0 || cell.Y % Arena.TileSize != 0 ||
            cell.X < 0 || cell.Y < 0 ||
            cell.X >= _arena.Width * Arena.TileSize ||
            cell.Y >= _arena.Height * Arena.TileSize)
            _errors.Add($"Cell ({cell.X}, {cell.Y}) lies outside the arena grid.");

        if (!_visited.Add((cell.X, cell.Y)))
            _errors.Add($"Duplicate cell ({cell.X}, {cell.Y}).");

        var block = cell.GetBlock();
        if (block is not null && block.Health <= 0)
            _errors.Add($"Destroyed block remains at ({cell.X}, {cell.Y}).");
    }

    private void FinishValidation()
    {
        if (_finished) return;
        _finished = true;

        if (_arena.Width <= 0 || _arena.Height <= 0)
        {
            _errors.Add("Arena dimensions must be positive.");
            return;
        }

        if (_visited.Count != _arena.Width * _arena.Height)
            _errors.Add($"Expected {_arena.Width * _arena.Height} unique cells, " +
                $"found {_visited.Count}.");

        for (int row = 0; row < _arena.Height; row++)
        for (int column = 0; column < _arena.Width; column++)
        {
            int x = column * Arena.TileSize;
            int y = row * Arena.TileSize;
            if (!_visited.Contains((x, y)))
                _errors.Add($"Missing cell ({x}, {y}).");

            bool boundary = row == 0 || column == 0 ||
                row == _arena.Height - 1 || column == _arena.Width - 1;
            var block = _arena.GetBlock(x, y);
            if (boundary && (block is null || block.IsDestructible))
                _errors.Add($"Outer wall at ({x}, {y}) must be indestructible.");
        }

        foreach (var pair in _arena.Blocks)
        {
            var (x, y) = pair.Key;
            if (!_visited.Contains((x, y)))
                _errors.Add($"Block at ({x}, {y}) does not match an arena cell.");
            if (pair.Value.IsDestroyed)
                _errors.Add($"Block at ({x}, {y}) has no health remaining.");
        }

        ValidateSpawn(_arena.Player1Spawn.X, _arena.Player1Spawn.Y, "P1");
        ValidateSpawn(_arena.Player2Spawn.X, _arena.Player2Spawn.Y, "P2");
        if (Math.Abs(_arena.Player1Spawn.X - _arena.Player2Spawn.X) < 30 &&
            Math.Abs(_arena.Player1Spawn.Y - _arena.Player2Spawn.Y) < 30)
            _errors.Add("P1 and P2 starting positions overlap.");
    }

    private void ValidateSpawn(int x, int y, string player)
    {
        if (!_arena.IsWalkable(x, y))
        {
            _errors.Add($"{player} starts inside a wall or outside the arena.");
            return;
        }

        var steps = new (int X, int Y)[]
        {
            (x + Arena.TileSize, y), (x - Arena.TileSize, y),
            (x, y + Arena.TileSize), (x, y - Arena.TileSize)
        };
        if (!steps.Any(step => _arena.IsWalkable(step.X, step.Y)))
            _errors.Add($"{player} has no free adjacent movement direction.");
    }

    public bool IsValid()
    {
        FinishValidation();
        return _errors.Count == 0;
    }

    public IReadOnlyList<string> GetErrors()
    {
        FinishValidation();
        return _errors.ToArray();
    }
}

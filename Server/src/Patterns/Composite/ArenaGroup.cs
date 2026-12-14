using Bomberman.Server.src.Patterns.Visitor;

namespace Bomberman.Server.src.Patterns.Composite;

// Composite: may contain both individual cells and other groups (e.g. arena -> rows -> cells).
public sealed class ArenaGroup : IArenaComponent
{
    private readonly List<IArenaComponent> _children = new();

    public string Name { get; }

    public ArenaGroup(string name)
    {
        Name = !string.IsNullOrWhiteSpace(name)
            ? name
            : throw new ArgumentException("Group name cannot be empty.", nameof(name));
    }

    public void Add(IArenaComponent component)
    {
        ArgumentNullException.ThrowIfNull(component);
        if (ReferenceEquals(component, this) ||
            (component is ArenaGroup group && group.ContainsGroup(this)))
            throw new InvalidOperationException("A composite group cannot contain itself or an ancestor.");
        if (_children.Contains(component))
            throw new InvalidOperationException("This component is already in the group.");
        _children.Add(component);
    }

    private bool ContainsGroup(ArenaGroup group) =>
        ReferenceEquals(this, group) ||
        _children.OfType<ArenaGroup>().Any(child => child.ContainsGroup(group));

    public bool Remove(IArenaComponent component) => _children.Remove(component);

    public IReadOnlyList<IArenaComponent> GetChildren() => _children.AsReadOnly();

    public int GetCellCount() => _children.Sum(child => child.GetCellCount());

    public void Accept(IArenaVisitor visitor)
    {
        ArgumentNullException.ThrowIfNull(visitor);
        visitor.Visit(this);
        foreach (var child in _children)
            child.Accept(visitor);
    }
}

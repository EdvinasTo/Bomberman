using Bomberman.Server.src.Patterns.Visitor;

namespace Bomberman.Server.src.Patterns.Composite;

// Common component for an individual cell (Leaf) and a group of cells (Composite).
public interface IArenaComponent
{
    int GetCellCount();
    void Accept(IArenaVisitor visitor);
}

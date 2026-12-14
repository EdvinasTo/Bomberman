using Bomberman.Server.src.Patterns.Composite;

namespace Bomberman.Server.src.Patterns.Visitor;

// Visitor uses double dispatch through ArenaCell.Accept and ArenaGroup.Accept.
public interface IArenaVisitor
{
    void Visit(ArenaCell cell);
    void Visit(ArenaGroup group);
}

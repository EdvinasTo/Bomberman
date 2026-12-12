namespace Bomberman.Server.src.Builder;

public sealed class ArenaDirector
{
    public Arena Construct(IArenaBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        return builder.BuildArena();
    }
}

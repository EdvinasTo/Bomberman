using Bomberman.Server.src.Patterns.Observer;

namespace Bomberman.Server.src.Patterns.State;

public sealed class FinishedState : IGameRoundState
{
    public FinishedState(IEnumerable<RoundPlayerResult> standings)
    {
        ArgumentNullException.ThrowIfNull(standings);
        var players = standings.ToArray();
        var survivors = players.Where(player => player.IsAlive).ToArray();
        WinnerSlot = survivors.Length == 1 ? survivors[0].Slot : 0;
        Results = new GameEvent(
            GameEventType.MatchResults,
            WinnerSlot: WinnerSlot,
            Results: players.Select(player =>
                (player.PlayerId, player.Slot, player.Health,
                    player.Blocks, player.Enemies, player.Opponents)).ToArray());
    }

    public int WinnerSlot { get; }
    public GameEvent Results { get; }
    public string Name => "Finished";
    public bool AllowsPlayerRegistration => false;
    public bool AllowsGameplay => false;
    public bool IsFinished => true;
}

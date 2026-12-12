namespace Bomberman.Server.src.Patterns.State;

public sealed record RoundPlayerResult(
    string PlayerId,
    int Slot,
    int Health,
    bool IsAlive,
    int Blocks,
    int Enemies,
    int Opponents);

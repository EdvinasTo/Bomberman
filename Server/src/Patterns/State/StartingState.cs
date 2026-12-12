namespace Bomberman.Server.src.Patterns.State;

public sealed class StartingState : IGameRoundState, IDisposable
{
    public static readonly TimeSpan CountdownDuration = TimeSpan.FromSeconds(3);

    private Timer? _timer;
    private bool _timerStarted;

    public string Name => "Starting";
    public bool AllowsPlayerRegistration => true;
    public bool AllowsGameplay => false;
    public bool IsFinished => false;

    internal void StartTimer(Action onElapsed)
    {
        if (_timerStarted)
            return;

        _timerStarted = true;
        _timer = new Timer(
            _ => onElapsed(), null, CountdownDuration, Timeout.InfiniteTimeSpan);
    }

    public void Dispose() => Interlocked.Exchange(ref _timer, null)?.Dispose();
}

using Bomberman.Server.src.Patterns.Observer;

namespace Bomberman.Server.src.Patterns.State;

public sealed class GameRoundContext
{
    private readonly object _stateLock = new();
    private IGameRoundState _currentState = new WaitingForPlayersState();

    public event Action<IGameRoundState>? StateChanged;

    public IGameRoundState CurrentState
    {
        get
        {
            lock (_stateLock)
                return _currentState;
        }
    }

    public bool AllowsPlayerRegistration => CurrentState.AllowsPlayerRegistration;
    public bool AllowsGameplay => CurrentState.AllowsGameplay;
    public bool IsWaiting => CurrentState is WaitingForPlayersState;
    public bool IsStarting => CurrentState is StartingState;
    public bool IsInProgress => CurrentState is InProgressState;
    public bool IsFinished => CurrentState.IsFinished;
    public GameEvent? FinishedResults => (CurrentState as FinishedState)?.Results;

    public bool BeginStarting()
    {
        lock (_stateLock)
        {
            if (_currentState is not WaitingForPlayersState)
                return false;

            TransitionTo(new StartingState());
            return true;
        }
    }

    public bool StartCountdown()
    {
        lock (_stateLock)
        {
            if (_currentState is not StartingState starting)
                return false;

            starting.StartTimer(() => CompleteStarting(starting));
            return true;
        }
    }

    private void CompleteStarting(StartingState starting)
    {
        lock (_stateLock)
        {
            if (!ReferenceEquals(_currentState, starting))
                return;

            TransitionTo(new InProgressState());
        }
    }

    public bool Finish(IEnumerable<RoundPlayerResult> standings)
    {
        ArgumentNullException.ThrowIfNull(standings);
        lock (_stateLock)
        {
            if (_currentState is not InProgressState)
                return false;

            TransitionTo(new FinishedState(standings));
            return true;
        }
    }

    public bool ReturnToWaiting()
    {
        lock (_stateLock)
        {
            if (_currentState is not FinishedState)
                return false;

            TransitionTo(new WaitingForPlayersState());
            return true;
        }
    }

    public bool CancelStarting()
    {
        lock (_stateLock)
        {
            if (_currentState is not StartingState)
                return false;

            TransitionTo(new WaitingForPlayersState());
            return true;
        }
    }

    private void TransitionTo(IGameRoundState nextState)
    {
        if (_currentState is IDisposable disposable)
            disposable.Dispose();
        _currentState = nextState;
        StateChanged?.Invoke(nextState);
    }
}

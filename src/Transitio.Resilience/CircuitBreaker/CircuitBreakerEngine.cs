namespace Transitio.Resilience;
 
/// <summary>
/// The circuit breaker state machine. All state changes happen under one lock and are tiny; user callbacks run after the lock is
/// released. Every transition bumps a generation number, so a call that finishes after the circuit moved on (it was isolated,
/// reset, re-opened ...) is ignored instead of corrupting the new state.
/// </summary>
internal sealed class CircuitBreakerEngine
{
    private readonly object _lock = new();
    private readonly CircuitBreakerOptions _options;
    private readonly TimeProvider _timeProvider;
 
    private CircuitState _state = CircuitState.Closed;
    private int _consecutiveFailures;
    private long _openedAt;
    private bool _trialInFlight;
    private long _generation;
 
    internal CircuitBreakerEngine(CircuitBreakerOptions options, TimeProvider timeProvider)
    {
        _options = options;
        _timeProvider = timeProvider;
    }
 
    internal readonly struct Admission
    {
        internal Admission(long generation, bool isTrial)
        {
            Generation = generation;
            IsTrial = isTrial;
        }
 
        internal long Generation { get; }
 
        internal bool IsTrial { get; }
    }
 
    internal CircuitState State
    {
        get
        {
            lock (_lock)
            {
                return _state;
            }
        }
    }
 
    /// <summary>Decides whether a call may run. Returns the callback to invoke (outside the lock), if any.</summary>
    internal Action? TryAdmit(out Admission admission, out CircuitBrokenException? rejection)
    {
        admission = default;
        rejection = null;
        Action? notify = null;
        lock (_lock)
        {
            switch (_state)
            {
                case CircuitState.Closed:
                    admission = new Admission(_generation, isTrial: false);
                    break;
 
                case CircuitState.Isolated:
                    rejection = new CircuitBrokenException(null, CircuitState.Isolated);
                    break;
 
                case CircuitState.Open:
                    var elapsed = _timeProvider.GetElapsedTime(_openedAt);
                    if (elapsed < _options.BreakDuration)
                    {
                        rejection = new CircuitBrokenException(_options.BreakDuration - elapsed, CircuitState.Open);
                        break;
                    }
 
                    notify = Transition(CircuitState.HalfOpen, _options.OnHalfOpened, outcome: null, breakDuration: null);
                    _trialInFlight = true;
                    admission = new Admission(_generation, isTrial: true);
                    break;
 
                case CircuitState.HalfOpen:
                    if (_trialInFlight)
                    {
                        rejection = new CircuitBrokenException(TimeSpan.Zero, CircuitState.HalfOpen);
                        break;
                    }
 
                    // The previous trial call was abandoned (the caller cancelled it): this call becomes the trial.
                    _trialInFlight = true;
                    admission = new Admission(_generation, isTrial: true);
                    break;
            }
        }
 
        return notify;
    }
 
    /// <summary>Records how an admitted call ended. <paramref name="handled"/> means the outcome counts as a failure.</summary>
    internal Action? Record(Admission admission, bool handled, Outcome outcome)
    {
        lock (_lock)
        {
            if (admission.Generation != _generation)
            {
                return null;    // the circuit moved on while this call was running
            }
 
            if (admission.IsTrial)
            {
                _trialInFlight = false;
                return handled ? Open(outcome) : Close();
            }
 
            if (!handled)
            {
                _consecutiveFailures = 0;
                return null;
            }
 
            return ++_consecutiveFailures >= _options.FailureThreshold ? Open(outcome) : null;
        }
    }
 
    /// <summary>A call ended without a verdict (cancelled by the caller, or the predicate threw): free the trial slot if it held it.</summary>
    internal void Abandon(Admission admission)
    {
        lock (_lock)
        {
            if (admission.IsTrial && admission.Generation == _generation)
            {
                _trialInFlight = false;
            }
        }
    }
 
    internal void Isolate()
    {
        Action? notify = null;
        lock (_lock)
        {
            if (_state != CircuitState.Isolated)
            {
                notify = Transition(CircuitState.Isolated, _options.OnOpened, outcome: null, breakDuration: null);
            }
        }
 
        notify?.Invoke();
    }
 
    internal void Reset()
    {
        Action? notify = null;
        lock (_lock)
        {
            _consecutiveFailures = 0;
            _trialInFlight = false;
            if (_state != CircuitState.Closed)
            {
                notify = Transition(CircuitState.Closed, _options.OnClosed, outcome: null, breakDuration: null);
            }
            else
            {
                _generation++;      // calls already running no longer count
            }
        }
 
        notify?.Invoke();
    }
 
    // The two helpers below are called with the lock held.
    private Action? Open(Outcome outcome)
    {
        _openedAt = _timeProvider.GetTimestamp();
        return Transition(CircuitState.Open, _options.OnOpened, outcome, _options.BreakDuration);
    }
 
    private Action? Close()
    {
        _consecutiveFailures = 0;
        return Transition(CircuitState.Closed, _options.OnClosed, outcome: null, breakDuration: null);
    }
 
    private Action? Transition(CircuitState next, Action<CircuitBreakerEventArgs>? callback, Outcome? outcome, TimeSpan? breakDuration)
    {
        var previous = _state;
        _state = next;
        _generation++;
 
        if (callback is null)
        {
            return null;
        }
 
        var args = new CircuitBreakerEventArgs(previous, next, outcome, breakDuration);
        return () => callback(args);
    }
}
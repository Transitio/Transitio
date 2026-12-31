namespace Transitio.Resilience;
 
/// <summary>The state of a circuit breaker.</summary>
public enum CircuitState
{
    /// <summary>Normal operation: calls run and failures are counted.</summary>
    Closed,
 
    /// <summary>Too many failures: calls are rejected with <see cref="CircuitBrokenException"/> until the break duration has passed.</summary>
    Open,
 
    /// <summary>The break duration has passed and a single trial call is running (or about to run); its outcome closes or re-opens the circuit.</summary>
    HalfOpen,
 
    /// <summary>Held open by <see cref="CircuitBreakerController.Isolate"/>: calls are rejected until <see cref="CircuitBreakerController.Reset"/>.</summary>
    Isolated,
}
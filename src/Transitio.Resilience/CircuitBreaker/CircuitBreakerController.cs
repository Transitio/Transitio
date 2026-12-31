namespace Transitio.Resilience;
 
/// <summary>
/// Controls and observes one circuit breaker: read its <see cref="State"/>, hold it open with <see cref="Isolate"/> (for example
/// for maintenance) and bring it back with <see cref="Reset"/>. Create one, set it as <see cref="CircuitBreakerOptions.Controller"/>
/// and keep it. A controller works once the pipeline using it has been built.
/// </summary>
public sealed class CircuitBreakerController
{
    private CircuitBreakerEngine? _engine;
 
    /// <summary>The current state. It stays <see cref="CircuitState.Open"/> after the break duration until the next call starts the trial.</summary>
    /// <exception cref="InvalidOperationException">The controller is not attached to a built pipeline yet.</exception>
    public CircuitState State => Engine.State;
 
    /// <summary>Opens the circuit and keeps it open, rejecting every call, until <see cref="Reset"/>. Results of calls already running are ignored.</summary>
    public void Isolate() => Engine.Isolate();
 
    /// <summary>Closes the circuit and clears the failure count. Results of calls already running are ignored.</summary>
    public void Reset() => Engine.Reset();
 
    private CircuitBreakerEngine Engine
        => _engine ?? throw new InvalidOperationException("The controller is not attached yet: build a pipeline with AddCircuitBreaker using these options first.");
 
    internal void Attach(CircuitBreakerEngine engine)
    {
        if (Interlocked.CompareExchange(ref _engine, engine, null) is not null)
        {
            throw new InvalidOperationException("This CircuitBreakerController is already attached to a circuit breaker. Use a separate controller for each breaker.");
        }
    }
}
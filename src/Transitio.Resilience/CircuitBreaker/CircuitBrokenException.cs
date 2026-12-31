namespace Transitio.Resilience;
 
/// <summary>Thrown instead of running the action while a circuit breaker is open (or isolated, or already running its trial call).</summary>
public sealed class CircuitBrokenException : Exception
{
    internal CircuitBrokenException(TimeSpan? retryAfter, CircuitState state)
        : base(CreateMessage(retryAfter, state))
    {
        RetryAfter = retryAfter;
        State = state;
    }
 
    /// <summary>
    /// How long until the circuit is expected to allow a call again: the rest of the break duration while open, zero while the
    /// trial call is running, and <see langword="null"/> when the circuit is isolated (it stays closed to calls until reset).
    /// </summary>
    public TimeSpan? RetryAfter { get; }
 
    /// <summary>The state that caused the rejection: <see cref="CircuitState.Open"/>, <see cref="CircuitState.HalfOpen"/> or <see cref="CircuitState.Isolated"/>.</summary>
    public CircuitState State { get; }
 
    private static string CreateMessage(TimeSpan? retryAfter, CircuitState state) => state switch
    {
        CircuitState.Isolated => "The circuit breaker is isolated and rejects all calls until it is reset.",
        CircuitState.HalfOpen => "The circuit breaker is testing the service with a trial call; this call was rejected.",
        _ => $"The circuit breaker is open and rejects calls; retry after {retryAfter}.",
    };
}
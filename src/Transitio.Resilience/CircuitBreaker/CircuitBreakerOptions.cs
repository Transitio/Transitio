namespace Transitio.Resilience;
 
/// <summary>Describes a circuit breaker state change; passed to <see cref="CircuitBreakerOptions.OnOpened"/>, <see cref="CircuitBreakerOptions.OnHalfOpened"/> and <see cref="CircuitBreakerOptions.OnClosed"/>.</summary>
public readonly struct CircuitBreakerEventArgs
{
    internal CircuitBreakerEventArgs(CircuitState previousState, CircuitState state, Outcome? outcome, TimeSpan? breakDuration)
    {
        PreviousState = previousState;
        State = state;
        Outcome = outcome;
        BreakDuration = breakDuration;
    }
 
    /// <summary>The state the circuit left.</summary>
    public CircuitState PreviousState { get; }
 
    /// <summary>The state the circuit entered.</summary>
    public CircuitState State { get; }
 
    /// <summary>The failed outcome that opened the circuit; <see langword="null"/> for other transitions.</summary>
    public Outcome? Outcome { get; }
 
    /// <summary>How long the circuit stays open (when it just opened because of failures); otherwise <see langword="null"/>.</summary>
    public TimeSpan? BreakDuration { get; }
}
 
/// <summary>Settings of the circuit breaker strategy. Pass to <see cref="ResiliencePipelineBuilder.AddCircuitBreaker(CircuitBreakerOptions)"/>.</summary>
public sealed class CircuitBreakerOptions
{
    /// <summary>How many failures in a row open the circuit. Default 5; must be at least 1.</summary>
    public int FailureThreshold { get; set; } = 5;
 
    /// <summary>How long the circuit stays open before one trial call is allowed. Default 30 seconds; must be greater than zero.</summary>
    public TimeSpan BreakDuration { get; set; } = TimeSpan.FromSeconds(30);
 
    /// <summary>
    /// Decides which outcomes count as failures. When <see langword="null"/> (the default) every exception does, except
    /// cancellation requested through the caller's token (which counts as neither success nor failure). Setting it, or using
    /// <see cref="Handle{TException}"/> / <see cref="HandleResult{TResult}"/>, replaces that default. Outcomes that are not handled
    /// count as successes and reset the failure count.
    /// </summary>
    public Func<Outcome, bool>? ShouldHandle { get; set; }
 
    /// <summary>
    /// A controller to isolate or reset this breaker by hand, or to read its state. It is bound to the pipeline that is built
    /// from these options; one controller cannot be used by two breakers.
    /// </summary>
    public CircuitBreakerController? Controller { get; set; }
 
    /// <summary>Called when the circuit opens (because of failures, or because it was isolated, see <see cref="CircuitBreakerEventArgs.State"/>).</summary>
    public Action<CircuitBreakerEventArgs>? OnOpened { get; set; }
 
    /// <summary>Called when the break duration is over and the trial call starts.</summary>
    public Action<CircuitBreakerEventArgs>? OnHalfOpened { get; set; }
 
    /// <summary>Called when the circuit closes again (after a successful trial call, or <see cref="CircuitBreakerController.Reset"/>).</summary>
    public Action<CircuitBreakerEventArgs>? OnClosed { get; set; }
 
    /// <summary>Count exceptions of type <typeparamref name="TException"/> (optionally only those matching <paramref name="filter"/>) as failures. This <b>replaces</b> the default (every exception); several calls combine with <i>or</i>.</summary>
    public CircuitBreakerOptions Handle<TException>(Func<TException, bool>? filter = null)
        where TException : Exception
    {
        ShouldHandle = OutcomeHandling.OrException(ShouldHandle, filter);
        return this;
    }
 
    /// <summary>Count a returned <typeparamref name="TResult"/> for which <paramref name="predicate"/> is true as a failure (the call still returns it). Replaces the default handling, so add <c>Handle&lt;Exception&gt;()</c> to keep counting exceptions.</summary>
    public CircuitBreakerOptions HandleResult<TResult>(Func<TResult, bool> predicate)
    {
        ShouldHandle = OutcomeHandling.OrResult(ShouldHandle, predicate);
        return this;
    }
 
    internal CircuitBreakerOptions Snapshot()
    {
        if (FailureThreshold < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(FailureThreshold), FailureThreshold, "FailureThreshold must be at least 1.");
        }
 
        if (BreakDuration <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(BreakDuration), BreakDuration, "BreakDuration must be greater than zero.");
        }
 
        return (CircuitBreakerOptions)MemberwiseClone();
    }
}
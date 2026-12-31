namespace Transitio.Resilience;
 
/// <summary>
/// Builds a <see cref="ResiliencePipeline"/>. Strategies run in the order they are added, outermost first: with
/// <c>AddRetry(...)</c> followed by another strategy, the retry wraps it. A builder is not thread-safe; the pipeline it builds is.
/// </summary>
public sealed class ResiliencePipelineBuilder
{
    private readonly List<Func<TimeProvider, ResilienceStrategy>> _factories = new();
 
    /// <summary>The clock used for every delay and timeout. Defaults to <see cref="TimeProvider.System"/>; tests can pass a fake one.</summary>
    public TimeProvider TimeProvider { get; set; } = TimeProvider.System;
 
    /// <summary>Adds a retry strategy configured by <paramref name="options"/> (copied now, so later changes to it have no effect).</summary>
    public ResiliencePipelineBuilder AddRetry(RetryOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var snapshot = options.Snapshot();
        _factories.Add(timeProvider => new RetryStrategy(snapshot, timeProvider));
        return this;
    }
 
    /// <summary>Adds a retry strategy with the default <see cref="RetryOptions"/> adjusted by <paramref name="configure"/>.</summary>
    public ResiliencePipelineBuilder AddRetry(Action<RetryOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        var options = new RetryOptions();
        configure(options);
        return AddRetry(options);
    }
 
    /// <summary>Adds a retry strategy with the default <see cref="RetryOptions"/>.</summary>
    public ResiliencePipelineBuilder AddRetry() => AddRetry(new RetryOptions());
 
    /// <summary>
    /// Adds a timeout strategy configured by <paramref name="options"/> (copied now). Its position decides what it limits: placed
    /// inside a retry it limits each attempt, placed outside it limits the whole call including the waits between retries.
    /// </summary>
    public ResiliencePipelineBuilder AddTimeout(TimeoutOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var snapshot = options.Snapshot();
        _factories.Add(timeProvider => new TimeoutStrategy(snapshot, timeProvider));
        return this;
    }
 
    /// <summary>Adds a timeout strategy that limits the action to <paramref name="timeout"/>.</summary>
    public ResiliencePipelineBuilder AddTimeout(TimeSpan timeout) => AddTimeout(new TimeoutOptions { Timeout = timeout });
 
    /// <summary>
    /// Adds a fallback strategy configured by <paramref name="options"/> (copied now): when a call fails (or returns an
    /// unacceptable result) the fallback produces the result instead. It applies to calls whose result type is exactly
    /// <typeparamref name="TResult"/>; other calls pass through. Usually added first, so it wraps the other strategies.
    /// </summary>
    public ResiliencePipelineBuilder AddFallback<TResult>(FallbackOptions<TResult> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var snapshot = options.Snapshot();
        _factories.Add(_ => new FallbackStrategy<TResult>(snapshot));
        return this;
    }
 
    /// <summary>
    /// Adds a fallback that returns <paramref name="value"/> when a call fails with an exception. (Named differently from
    /// <c>AddFallback</c> so that <c>null</c> is a valid value and never ambiguous with the options overload.)
    /// </summary>
    public ResiliencePipelineBuilder AddFallbackValue<TResult>(TResult value)
        => AddFallback(new FallbackOptions<TResult> { FallbackAction = (_, _) => new ValueTask<TResult>(value) });
 
    /// <summary>Adds a fallback that calls <paramref name="fallbackAction"/> when a call fails with an exception.</summary>
    public ResiliencePipelineBuilder AddFallback<TResult>(Func<Outcome, CancellationToken, ValueTask<TResult>> fallbackAction)
    {
        ArgumentNullException.ThrowIfNull(fallbackAction);
        return AddFallback(new FallbackOptions<TResult> { FallbackAction = fallbackAction });
    }
 
    /// <summary>
    /// Adds a circuit breaker configured by <paramref name="options"/> (copied now): after <see cref="CircuitBreakerOptions.FailureThreshold"/>
    /// failures in a row it rejects calls with <see cref="CircuitBrokenException"/> for <see cref="CircuitBreakerOptions.BreakDuration"/>,
    /// then lets one trial call through. The breaker's state belongs to the pipeline that is built and is shared by every call on it.
    /// </summary>
    public ResiliencePipelineBuilder AddCircuitBreaker(CircuitBreakerOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var snapshot = options.Snapshot();
        _factories.Add(timeProvider => new CircuitBreakerStrategy(snapshot, timeProvider));
        return this;
    }
 
    /// <summary>Adds a circuit breaker with the default <see cref="CircuitBreakerOptions"/> adjusted by <paramref name="configure"/>.</summary>
    public ResiliencePipelineBuilder AddCircuitBreaker(Action<CircuitBreakerOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        var options = new CircuitBreakerOptions();
        configure(options);
        return AddCircuitBreaker(options);
    }
 
    /// <summary>Builds the pipeline. An empty builder returns <see cref="ResiliencePipeline.Empty"/>.</summary>
    public ResiliencePipeline Build()
    {
        if (_factories.Count == 0)
        {
            return ResiliencePipeline.Empty;
        }
 
        var timeProvider = TimeProvider ?? throw new InvalidOperationException("TimeProvider must not be null.");
        var strategies = new ResilienceStrategy[_factories.Count];
        for (var i = 0; i < strategies.Length; i++)
        {
            strategies[i] = _factories[i](timeProvider);
        }
 
        return new ResiliencePipeline(strategies);
    }
}
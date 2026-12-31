namespace Transitio.Resilience;
 
/// <summary>Describes a fallback that is about to run; passed to <see cref="FallbackOptions{TResult}.OnFallback"/>.</summary>
public readonly struct FallbackEventArgs
{
    internal FallbackEventArgs(Outcome outcome) => Outcome = outcome;
 
    /// <summary>The failed (or unacceptable) outcome the fallback replaces.</summary>
    public Outcome Outcome { get; }
}
 
/// <summary>
/// Settings of the fallback strategy. Pass to <see cref="ResiliencePipelineBuilder.AddFallback{TResult}(FallbackOptions{TResult})"/>.
/// </summary>
/// <typeparam name="TResult">
/// The result type the fallback produces. The strategy only applies to calls whose result type is exactly this type; any other
/// call passes through untouched.
/// </typeparam>
public sealed class FallbackOptions<TResult>
{
    /// <summary>Produces the replacement result. Required. An exception it throws propagates to the caller.</summary>
    public Func<Outcome, CancellationToken, ValueTask<TResult>>? FallbackAction { get; set; }
 
    /// <summary>
    /// Decides which outcomes are replaced. When <see langword="null"/> (the default) every exception is, except cancellation
    /// requested through the caller's token. Setting it, or using <see cref="Handle{TException}"/> /
    /// <see cref="HandleResult{TOutcome}"/>, replaces that default (and captures results in <see cref="Outcome.Result"/>).
    /// A cancelled caller token never triggers the fallback.
    /// </summary>
    public Func<Outcome, bool>? ShouldHandle { get; set; }
 
    /// <summary>Called just before <see cref="FallbackAction"/> runs.</summary>
    public Action<FallbackEventArgs>? OnFallback { get; set; }
 
    /// <summary>Replace exceptions of type <typeparamref name="TException"/> (optionally only those matching <paramref name="filter"/>). This <b>replaces</b> the default (every exception); several calls combine with <i>or</i>.</summary>
    public FallbackOptions<TResult> Handle<TException>(Func<TException, bool>? filter = null)
        where TException : Exception
    {
        ShouldHandle = OutcomeHandling.OrException(ShouldHandle, filter);
        return this;
    }
 
    /// <summary>Replace a returned <typeparamref name="TOutcome"/> for which <paramref name="predicate"/> is true. Replaces the default handling, so add <c>Handle&lt;Exception&gt;()</c> to keep replacing exceptions.</summary>
    public FallbackOptions<TResult> HandleResult<TOutcome>(Func<TOutcome, bool> predicate)
    {
        ShouldHandle = OutcomeHandling.OrResult(ShouldHandle, predicate);
        return this;
    }
 
    internal FallbackOptions<TResult> Snapshot()
    {
        if (FallbackAction is null)
        {
            throw new ArgumentException("FallbackAction must be set.", nameof(FallbackAction));
        }
 
        return (FallbackOptions<TResult>)MemberwiseClone();
    }
}
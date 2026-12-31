namespace Transitio.Resilience;
 
/// <summary>Settings of the retry strategy. Pass to <see cref="ResiliencePipelineBuilder.AddRetry(RetryOptions)"/>.</summary>
public sealed class RetryOptions
{
    /// <summary>How many times to retry after the first attempt (so up to <c>1 + MaxRetryAttempts</c> calls). Default 3; 0 disables retrying.</summary>
    public int MaxRetryAttempts { get; set; } = 3;
 
    /// <summary>The base wait before a retry. Default 2 seconds.</summary>
    public TimeSpan Delay { get; set; } = TimeSpan.FromSeconds(2);
 
    /// <summary>How the wait grows between retries. Default <see cref="BackoffType.Constant"/>.</summary>
    public BackoffType BackoffType { get; set; } = BackoffType.Constant;
 
    /// <summary>Upper bound for the computed wait (applied after backoff and jitter), or <see langword="null"/> for none. It does not apply to a wait returned by <see cref="DelayGenerator"/>.</summary>
    public TimeSpan? MaxDelay { get; set; }
 
    /// <summary>
    /// Multiplies every computed wait by a random factor in [0.5, 1.5) so that many callers do not retry in lockstep.
    /// </summary>
    public bool UseJitter { get; set; }
 
    /// <summary>
    /// Replaces the computed wait. Return <see langword="null"/> to keep <see cref="RetryDelayContext.DefaultDelay"/>; a negative
    /// value counts as zero.
    /// </summary>
    public Func<RetryDelayContext, TimeSpan?>? DelayGenerator { get; set; }
 
    /// <summary>
    /// Decides which outcomes are retried. When <see langword="null"/> (the default) every exception is retried except
    /// cancellation requested through the caller's token. Setting it, or using <see cref="Handle{TException}"/> /
    /// <see cref="HandleResult{TResult}"/>, replaces that default (so results are captured in <see cref="Outcome.Result"/>).
    /// A cancelled caller token is never retried whatever the predicate says.
    /// </summary>
    public Func<Outcome, bool>? ShouldHandle { get; set; }
 
    /// <summary>Called before each retry (and its wait, which may be zero), with the retry number, the wait and the failed outcome. Not called for the final failure.</summary>
    public Action<RetryEventArgs>? OnRetry { get; set; }
 
    /// <summary>Source of the random numbers in [0, 1) used for jitter. Default <see cref="Random.Shared"/>; set a fixed one in tests.</summary>
    public Func<double>? RandomSource { get; set; }
 
    /// <summary>Retry exceptions of type <typeparamref name="TException"/> (and derived types), optionally only those matching <paramref name="filter"/>. This <b>replaces</b> the default (every exception): afterwards only handled exceptions are retried. Several calls combine with <i>or</i>.</summary>
    public RetryOptions Handle<TException>(Func<TException, bool>? filter = null)
        where TException : Exception
    {
        ShouldHandle = OutcomeHandling.OrException(ShouldHandle, filter);
        return this;
    }
 
    /// <summary>Retry when the action returns a <typeparamref name="TResult"/> for which <paramref name="predicate"/> is true (for example an HTTP 503). Replaces the default handling, so add <c>Handle&lt;Exception&gt;()</c> to keep retrying exceptions.</summary>
    public RetryOptions HandleResult<TResult>(Func<TResult, bool> predicate)
    {
        ShouldHandle = OutcomeHandling.OrResult(ShouldHandle, predicate);
        return this;
    }
 
    internal RetryOptions Snapshot()
    {
        if (MaxRetryAttempts < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(MaxRetryAttempts), MaxRetryAttempts, "MaxRetryAttempts must be 0 or greater.");
        }
 
        if (Delay < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(Delay), Delay, "Delay must not be negative.");
        }
 
        if (MaxDelay is { } max && max < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(MaxDelay), max, "MaxDelay must not be negative.");
        }
 
        if (!Enum.IsDefined(BackoffType))
        {
            throw new ArgumentOutOfRangeException(nameof(BackoffType), BackoffType, "Unknown backoff type.");
        }
 
        return (RetryOptions)MemberwiseClone();
    }
}
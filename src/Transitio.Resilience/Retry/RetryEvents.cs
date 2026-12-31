namespace Transitio.Resilience;
 
/// <summary>Describes an upcoming retry; passed to <see cref="RetryOptions.OnRetry"/>.</summary>
public readonly struct RetryEventArgs
{
    internal RetryEventArgs(int retryNumber, TimeSpan delay, Outcome outcome)
    {
        RetryNumber = retryNumber;
        Delay = delay;
        Outcome = outcome;
    }
 
    /// <summary>1 for the first retry, 2 for the second, and so on.</summary>
    public int RetryNumber { get; }
 
    /// <summary>How long the strategy waits before this retry.</summary>
    public TimeSpan Delay { get; }
 
    /// <summary>The failed attempt that triggers this retry.</summary>
    public Outcome Outcome { get; }
}
 
/// <summary>Input of <see cref="RetryOptions.DelayGenerator"/>.</summary>
public readonly struct RetryDelayContext
{
    internal RetryDelayContext(int retryNumber, TimeSpan defaultDelay, Outcome outcome)
    {
        RetryNumber = retryNumber;
        DefaultDelay = defaultDelay;
        Outcome = outcome;
    }
 
    /// <summary>1 for the first retry, 2 for the second, and so on.</summary>
    public int RetryNumber { get; }
 
    /// <summary>The delay the strategy computed from <see cref="RetryOptions.BackoffType"/>, jitter and <see cref="RetryOptions.MaxDelay"/>.</summary>
    public TimeSpan DefaultDelay { get; }
 
    /// <summary>The failed attempt that triggers this retry.</summary>
    public Outcome Outcome { get; }
}
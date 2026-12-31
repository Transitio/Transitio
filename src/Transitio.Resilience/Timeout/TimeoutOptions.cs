namespace Transitio.Resilience;
 
/// <summary>Describes a timeout that fired; passed to <see cref="TimeoutOptions.OnTimeout"/>.</summary>
public readonly struct TimeoutEventArgs
{
    internal TimeoutEventArgs(TimeSpan timeout) => Timeout = timeout;
 
    /// <summary>The time limit that was exceeded.</summary>
    public TimeSpan Timeout { get; }
}
 
/// <summary>Settings of the timeout strategy. Pass to <see cref="ResiliencePipelineBuilder.AddTimeout(TimeoutOptions)"/>.</summary>
public sealed class TimeoutOptions
{
    /// <summary>
    /// The time the action may run. Must be greater than zero and at most <c>int.MaxValue</c> milliseconds (about 24.8 days), or
    /// <see cref="System.Threading.Timeout.InfiniteTimeSpan"/> for no limit. Default 30 seconds.
    /// </summary>
    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(30);
 
    /// <summary>Called when the time limit is exceeded, just before <see cref="TimeoutRejectedException"/> is thrown.</summary>
    public Action<TimeoutEventArgs>? OnTimeout { get; set; }
 
    internal TimeoutOptions Snapshot()
    {
        if (Timeout != System.Threading.Timeout.InfiniteTimeSpan && (Timeout <= TimeSpan.Zero || Timeout > TimeSpan.FromMilliseconds(int.MaxValue)))
        {
            throw new ArgumentOutOfRangeException(nameof(Timeout), Timeout, "Timeout must be greater than zero and at most int.MaxValue milliseconds, or InfiniteTimeSpan.");
        }
 
        return (TimeoutOptions)MemberwiseClone();
    }
}
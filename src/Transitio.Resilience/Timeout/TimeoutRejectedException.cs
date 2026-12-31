namespace Transitio.Resilience;
 
/// <summary>
/// Thrown by a timeout strategy when the action did not finish within the allowed time (and honored its cancellation token).
/// It derives from <see cref="TimeoutException"/>, so a retry strategy's default handling retries it.
/// </summary>
public sealed class TimeoutRejectedException : TimeoutException
{
    /// <summary>Creates the exception for a timeout of <paramref name="timeout"/>.</summary>
    public TimeoutRejectedException(TimeSpan timeout)
        : this(timeout, null)
    {
    }
 
    /// <summary>Creates the exception for a timeout of <paramref name="timeout"/> caused by <paramref name="innerException"/>.</summary>
    public TimeoutRejectedException(TimeSpan timeout, Exception? innerException)
        : base($"The operation did not complete within the allowed time of {timeout}.", innerException)
        => Timeout = timeout;
 
    /// <summary>The time limit that was exceeded.</summary>
    public TimeSpan Timeout { get; }
}
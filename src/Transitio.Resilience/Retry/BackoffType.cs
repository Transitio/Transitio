namespace Transitio.Resilience;
 
/// <summary>How the wait between retries grows.</summary>
public enum BackoffType
{
    /// <summary>Every wait is <see cref="RetryOptions.Delay"/>.</summary>
    Constant,
 
    /// <summary>The n-th wait is <c>Delay * n</c>.</summary>
    Linear,
 
    /// <summary>The n-th wait is <c>Delay * 2^(n-1)</c>.</summary>
    Exponential,
}
namespace Transitio.Resilience;
 
/// <summary>
/// What an execution produced: an exception, or a result. Passed to <c>ShouldHandle</c> predicates and to callbacks such as
/// <see cref="RetryOptions.OnRetry"/>.
/// </summary>
/// <remarks>
/// The result is only captured (and a value-type result only boxed) when the strategy has a custom
/// <c>ShouldHandle</c> predicate; with the default exception-only handling <see cref="Result"/> stays <see langword="null"/>.
/// </remarks>
public readonly struct Outcome
{
    private readonly bool _hasResult;
 
    private Outcome(Exception? exception, object? result, bool hasResult)
    {
        Exception = exception;
        Result = result;
        _hasResult = hasResult;
    }
 
    /// <summary>The exception the action threw, or <see langword="null"/> when it completed.</summary>
    public Exception? Exception { get; }
 
    /// <summary>The result the action returned, when one was captured (see the remarks); otherwise <see langword="null"/>.</summary>
    public object? Result { get; }
 
    /// <summary><see langword="true"/> when the action completed without throwing.</summary>
    public bool IsSuccess => Exception is null;
 
    /// <summary>
    /// Reads <see cref="Result"/> as <typeparamref name="T"/>; <see langword="false"/> when the outcome is an exception, the result
    /// was not captured, or it is another type. A <see langword="null"/> result reads as <see langword="null"/> for reference
    /// and nullable value types (<c>string</c>, <c>int?</c>) and is not an <c>int</c>.
    /// </summary>
    public bool TryGetResult<T>(out T value)
    {
        if (_hasResult)
        {
            if (Result is T typed)
            {
                value = typed;
                return true;
            }
 
            if (Result is null && default(T) is null)
            {
                value = default!;
                return true;
            }
        }
 
        value = default!;
        return false;
    }
 
    /// <summary>Creates an outcome for a returned result.</summary>
    public static Outcome FromResult(object? result) => new(null, result, hasResult: true);
 
    /// <summary>Creates an outcome for a thrown exception.</summary>
    public static Outcome FromException(Exception exception)
        => new(exception ?? throw new ArgumentNullException(nameof(exception)), null, hasResult: false);
}
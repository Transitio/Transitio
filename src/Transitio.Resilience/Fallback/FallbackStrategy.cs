using System.Runtime.ExceptionServices;
 
namespace Transitio.Resilience;
 
internal sealed class FallbackStrategy<TFallback> : ResilienceStrategy
{
    private readonly FallbackOptions<TFallback> _options;
 
    internal FallbackStrategy(FallbackOptions<TFallback> options) => _options = options;
 
    internal override ValueTask<T> ExecuteAsync<T>(Func<CancellationToken, ValueTask<T>> next, CancellationToken cancellationToken)
    {
        // The fallback only knows how to produce TFallback, so it applies to calls of exactly that result type.
        if (typeof(T) != typeof(TFallback))
        {
            return next(cancellationToken);
        }
 
        return (ValueTask<T>)(object)RunAsync((Func<CancellationToken, ValueTask<TFallback>>)(object)next, cancellationToken);
    }
 
    private async ValueTask<TFallback> RunAsync(Func<CancellationToken, ValueTask<TFallback>> next, CancellationToken cancellationToken)
    {
        TFallback result = default!;
        Exception? error = null;
        try
        {
            result = await next(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            error = ex;
        }
 
        // The predicate runs outside the try block so an exception from user code is not mistaken for a failed call.
        Outcome outcome;
        if (error is null)
        {
            if (_options.ShouldHandle is not { } handleResult)
            {
                return result;
            }
 
            outcome = Outcome.FromResult(result);
            if (!handleResult(outcome))
            {
                return result;
            }
        }
        else
        {
            outcome = Outcome.FromException(error);
            if (_options.ShouldHandle is { } handle && !handle(outcome))
            {
                ExceptionDispatchInfo.Capture(error).Throw();
            }
        }
 
        _options.OnFallback?.Invoke(new FallbackEventArgs(outcome));
        return await _options.FallbackAction!(outcome, cancellationToken).ConfigureAwait(false);
    }
}
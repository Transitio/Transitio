using System.Runtime.ExceptionServices;
 
namespace Transitio.Resilience;
 
internal sealed class CircuitBreakerStrategy : ResilienceStrategy
{
    private readonly CircuitBreakerOptions _options;
    private readonly CircuitBreakerEngine _engine;
 
    internal CircuitBreakerStrategy(CircuitBreakerOptions options, TimeProvider timeProvider)
    {
        _options = options;
        _engine = new CircuitBreakerEngine(options, timeProvider);
        options.Controller?.Attach(_engine);
    }
 
    internal override async ValueTask<T> ExecuteAsync<T>(Func<CancellationToken, ValueTask<T>> next, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
 
        var admitted = _engine.TryAdmit(out var admission, out var rejection);
        if (rejection is not null)
        {
            throw rejection;
        }
 
        var settled = false;
        try
        {
            // Inside the try: if the OnHalfOpened callback throws, the finally frees the trial slot it was just given.
            admitted?.Invoke();
 
            T result = default!;
            Exception? error = null;
            try
            {
                result = await next(cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                error = ex;
            }
 
            // The predicate runs outside the try block and before the verdict is recorded; if it throws, nothing is recorded.
            Outcome outcome;
            bool failed;
            if (error is null)
            {
                outcome = _options.ShouldHandle is null ? default : Outcome.FromResult(result);
                failed = _options.ShouldHandle is { } handleResult && handleResult(outcome);
            }
            else
            {
                outcome = Outcome.FromException(error);
                failed = _options.ShouldHandle is not { } handle || handle(outcome);
            }
 
            settled = true;
            _engine.Record(admission, failed, outcome)?.Invoke();
 
            if (error is not null)
            {
                ExceptionDispatchInfo.Capture(error).Throw();
            }
 
            return result;
        }
        finally
        {
            if (!settled)
            {
                _engine.Abandon(admission);
            }
        }
    }
}
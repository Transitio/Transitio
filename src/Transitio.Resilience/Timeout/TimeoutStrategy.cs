namespace Transitio.Resilience;
 
internal sealed class TimeoutStrategy : ResilienceStrategy
{
    private readonly TimeoutOptions _options;
    private readonly TimeProvider _timeProvider;
 
    internal TimeoutStrategy(TimeoutOptions options, TimeProvider timeProvider)
    {
        _options = options;
        _timeProvider = timeProvider;
    }
 
    internal override async ValueTask<T> ExecuteAsync<T>(Func<CancellationToken, ValueTask<T>> next, CancellationToken cancellationToken)
    {
        // An InfiniteTimeSpan limit simply never fires.
        using var timeoutSource = new CancellationTokenSource(_options.Timeout, _timeProvider);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutSource.Token);
        try
        {
            return await next(linked.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException ex) when (timeoutSource.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            // Our timer fired and the caller did not cancel: this is a timeout. (A caller cancellation always wins.)
            _options.OnTimeout?.Invoke(new TimeoutEventArgs(_options.Timeout));
            throw new TimeoutRejectedException(_options.Timeout, ex);
        }
    }
}
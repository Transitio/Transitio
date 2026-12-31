using System.Runtime.ExceptionServices;
 
namespace Transitio.Resilience;
 
internal sealed class RetryStrategy : ResilienceStrategy
{
    // Task.Delay accepts at most int.MaxValue milliseconds (about 24.8 days).
    private static readonly TimeSpan LongestDelay = TimeSpan.FromMilliseconds(int.MaxValue);
 
    private readonly RetryOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly Func<double> _random;
 
    internal RetryStrategy(RetryOptions options, TimeProvider timeProvider)
    {
        _options = options;
        _timeProvider = timeProvider;
        _random = options.RandomSource ?? Random.Shared.NextDouble;
    }
 
    internal override async ValueTask<T> ExecuteAsync<T>(Func<CancellationToken, ValueTask<T>> next, CancellationToken cancellationToken)
    {
        var retries = 0;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
 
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
 
            // The predicates run outside the try block so that an exception from user code is not mistaken for a failed attempt.
            Outcome outcome;
            if (error is null)
            {
                if (_options.ShouldHandle is not { } handleResult)
                {
                    return result;
                }
 
                outcome = Outcome.FromResult(result);
                if (retries >= _options.MaxRetryAttempts || !handleResult(outcome))
                {
                    return result;
                }
            }
            else
            {
                outcome = Outcome.FromException(error);
                if (retries >= _options.MaxRetryAttempts || !ShouldRetryException(outcome))
                {
                    ExceptionDispatchInfo.Capture(error).Throw();
                }
            }
 
            retries++;
            var delay = ComputeDelay(retries, outcome);
            _options.OnRetry?.Invoke(new RetryEventArgs(retries, delay, outcome));
            if (delay > TimeSpan.Zero)
            {
                await Task.Delay(delay, _timeProvider, cancellationToken).ConfigureAwait(false);
            }
        }
    }
 
    private bool ShouldRetryException(Outcome outcome)
        => _options.ShouldHandle is { } handle ? handle(outcome) : true;
 
    private TimeSpan ComputeDelay(int retryNumber, Outcome outcome)
    {
        var ticks = (double)_options.Delay.Ticks;
        switch (_options.BackoffType)
        {
            case BackoffType.Linear:
                ticks *= retryNumber;
                break;
            case BackoffType.Exponential:
                ticks *= Math.Pow(2, retryNumber - 1);
                break;
        }
 
        if (_options.UseJitter)
        {
            ticks *= 0.5 + _random();
        }
 
        var delay = TimeSpan.FromTicks((long)ticks);   // double -> long saturates on .NET 9+, the final clamp below handles the rest
        if (_options.MaxDelay is { } max && delay > max)
        {
            delay = max;
        }
 
        if (_options.DelayGenerator is { } generator && generator(new RetryDelayContext(retryNumber, delay, outcome)) is { } custom)
        {
            delay = custom;
        }
 
        if (delay < TimeSpan.Zero)
        {
            return TimeSpan.Zero;
        }
 
        return delay > LongestDelay ? LongestDelay : delay;
    }
}
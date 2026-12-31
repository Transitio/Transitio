using Microsoft.Extensions.Time.Testing;
 
namespace Transitio.Resilience.Tests;
 
public class TimeoutTests
{
    private static ResiliencePipeline Pipeline(FakeTimeProvider time, TimeSpan timeout, Action<TimeoutOptions>? configure = null)
    {
        var options = new TimeoutOptions { Timeout = timeout };
        configure?.Invoke(options);
        return new ResiliencePipelineBuilder { TimeProvider = time }.AddTimeout(options).Build();
    }
 
    // An action that runs until its token is cancelled.
    private static async ValueTask<int> Hang(CancellationToken ct)
    {
        await Task.Delay(System.Threading.Timeout.InfiniteTimeSpan, ct);
        return 0;
    }
 
    [Fact]
    public async Task An_action_that_finishes_in_time_returns_its_result()
    {
        var time = new FakeTimeProvider();
        var pipeline = Pipeline(time, TimeSpan.FromSeconds(5));
 
        Assert.Equal(7, await pipeline.ExecuteAsync(ct => new ValueTask<int>(7)));
    }
 
    [Fact]
    public async Task The_action_is_cancelled_at_exactly_the_limit_and_the_timeout_is_reported()
    {
        var time = new FakeTimeProvider();
        var pipeline = Pipeline(time, TimeSpan.FromHours(1));
 
        var pending = pipeline.ExecuteAsync(Hang).AsTask();
 
        time.Advance(TimeSpan.FromHours(1) - TimeSpan.FromMilliseconds(1));
        await TestSupport.SettleAsync();
        Assert.False(pending.IsCompleted);          // one millisecond short
 
        time.Advance(TimeSpan.FromMilliseconds(1));
        var ex = await Assert.ThrowsAsync<TimeoutRejectedException>(() => pending);
        Assert.Equal(TimeSpan.FromHours(1), ex.Timeout);
        Assert.IsAssignableFrom<OperationCanceledException>(ex.InnerException);
        Assert.IsAssignableFrom<TimeoutException>(ex);
    }
 
    [Fact]
    public async Task The_token_the_action_receives_is_linked_to_the_callers_token()
    {
        var time = new FakeTimeProvider();
        var pipeline = Pipeline(time, TimeSpan.FromHours(1));
        using var cts = new CancellationTokenSource();
        CancellationToken seen = default;
 
        var pending = pipeline.ExecuteAsync(ct => { seen = ct; return Hang(ct); }, cts.Token).AsTask();
        Assert.False(seen.IsCancellationRequested);
        cts.Cancel();
 
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
        Assert.True(seen.IsCancellationRequested);
    }
 
    [Fact]
    public async Task Caller_cancellation_is_reported_as_cancellation_not_as_a_timeout()
    {
        var time = new FakeTimeProvider();
        var pipeline = Pipeline(time, TimeSpan.FromSeconds(5));
        using var cts = new CancellationTokenSource();
 
        var pending = pipeline.ExecuteAsync(Hang, cts.Token).AsTask();
        cts.Cancel();
 
        var ex = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
        Assert.IsNotType<TimeoutRejectedException>(ex);
    }
 
    [Fact]
    public async Task Caller_cancellation_wins_even_when_the_timer_also_fired()
    {
        var time = new FakeTimeProvider();
        var pipeline = Pipeline(time, TimeSpan.FromSeconds(5));
        using var cts = new CancellationTokenSource();
        var release = new TaskCompletionSource();
 
        var pending = pipeline.ExecuteAsync(async ct =>
        {
            await release.Task;             // ignores the token until released
            ct.ThrowIfCancellationRequested();
            return 1;
        }, cts.Token).AsTask();
 
        cts.Cancel();
        time.Advance(TimeSpan.FromSeconds(5));      // timer fires as well
        release.SetResult();
 
        var ex = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
        Assert.IsNotType<TimeoutRejectedException>(ex);
    }
 
    [Fact]
    public async Task A_result_that_arrives_after_the_timer_fired_still_wins_when_the_action_ignores_its_token()
    {
        var time = new FakeTimeProvider();
        var pipeline = Pipeline(time, TimeSpan.FromSeconds(5));
        var release = new TaskCompletionSource<int>();
 
        var pending = pipeline.ExecuteAsync(ct => new ValueTask<int>(release.Task)).AsTask();
        time.Advance(TimeSpan.FromSeconds(10));
        await TestSupport.SettleAsync();
        Assert.False(pending.IsCompleted);          // the timeout is optimistic: it cannot stop a callee that ignores the token
 
        release.SetResult(99);
        Assert.Equal(99, await pending);
    }
 
    [Fact]
    public async Task Another_exception_after_the_timer_fired_propagates_unchanged()
    {
        var time = new FakeTimeProvider();
        var pipeline = Pipeline(time, TimeSpan.FromSeconds(5));
        var release = new TaskCompletionSource();
 
        var pending = pipeline.ExecuteAsync<int>(async ct =>
        {
            await release.Task;
            throw new InvalidOperationException("unrelated failure");
        }).AsTask();
        time.Advance(TimeSpan.FromSeconds(10));
        release.SetResult();
 
        await Assert.ThrowsAsync<InvalidOperationException>(() => pending);
    }
 
    [Fact]
    public async Task A_cancellation_the_timer_did_not_cause_passes_through_unchanged()
    {
        var time = new FakeTimeProvider();
        var pipeline = Pipeline(time, TimeSpan.FromSeconds(5));
        var own = new OperationCanceledException("cancelled by the callee itself");
 
        var ex = await Assert.ThrowsAsync<OperationCanceledException>(async () =>
            await pipeline.ExecuteAsync<int>(ct => throw own));
 
        Assert.Same(own, ex);
    }
 
    [Fact]
    public async Task OnTimeout_is_called_once_with_the_limit()
    {
        var time = new FakeTimeProvider();
        var seen = new List<TimeSpan>();
        var pipeline = Pipeline(time, TimeSpan.FromSeconds(2), o => o.OnTimeout = a => seen.Add(a.Timeout));
 
        var pending = pipeline.ExecuteAsync(Hang).AsTask();
        time.Advance(TimeSpan.FromSeconds(2));
        await Assert.ThrowsAsync<TimeoutRejectedException>(() => pending);
 
        Assert.Equal(new[] { TimeSpan.FromSeconds(2) }, seen);
    }
 
    [Fact]
    public async Task Every_call_gets_its_own_timer()
    {
        var time = new FakeTimeProvider();
        var pipeline = Pipeline(time, TimeSpan.FromSeconds(5));
 
        var first = pipeline.ExecuteAsync(Hang).AsTask();
        time.Advance(TimeSpan.FromSeconds(5));
        await Assert.ThrowsAsync<TimeoutRejectedException>(() => first);
 
        // The second call starts a fresh 5 s window: 4 s later it is still running, at 5 s it times out.
        var second = pipeline.ExecuteAsync(Hang).AsTask();
        time.Advance(TimeSpan.FromSeconds(4));
        await TestSupport.SettleAsync();
        Assert.False(second.IsCompleted);
        time.Advance(TimeSpan.FromSeconds(1));
        await Assert.ThrowsAsync<TimeoutRejectedException>(() => second);
    }
 
    [Fact]
    public async Task Inside_a_retry_the_timeout_limits_each_attempt()
    {
        var time = new FakeTimeProvider();
        var calls = 0;
        var pipeline = new ResiliencePipelineBuilder { TimeProvider = time }
            .AddRetry(o => { o.MaxRetryAttempts = 1; o.Delay = TimeSpan.Zero; })
            .AddTimeout(TimeSpan.FromSeconds(5))
            .Build();
 
        var pending = pipeline.ExecuteAsync(ct => ++calls == 1 ? Hang(ct) : new ValueTask<int>(42)).AsTask();
        time.Advance(TimeSpan.FromSeconds(5));          // attempt 1 times out; the retry (default handling) runs attempt 2
 
        Assert.Equal(42, await pending);
        Assert.Equal(2, calls);
    }
 
    [Fact]
    public async Task Outside_a_retry_the_timeout_limits_the_whole_call_including_the_waits()
    {
        var time = new FakeTimeProvider();
        var calls = 0;
        var pipeline = new ResiliencePipelineBuilder { TimeProvider = time }
            .AddTimeout(TimeSpan.FromSeconds(5))
            .AddRetry(o => { o.MaxRetryAttempts = 10; o.Delay = TimeSpan.FromSeconds(3); })
            .Build();
 
        var pending = pipeline.ExecuteAsync<int>(ct => { calls++; throw new InvalidOperationException("fails"); }).AsTask();
        Assert.Equal(1, calls);
        time.Advance(TimeSpan.FromSeconds(3));          // first retry wait ends: attempt 2 fails, next wait starts
        await TestSupport.WaitUntilAsync(() => calls == 2);
        time.Advance(TimeSpan.FromSeconds(2));          // 5 s in total: the overall limit cuts the second wait short
 
        var ex = await Assert.ThrowsAsync<TimeoutRejectedException>(() => pending);
        Assert.Equal(TimeSpan.FromSeconds(5), ex.Timeout);
        Assert.Equal(2, calls);
    }
 
    [Fact]
    public async Task InfiniteTimeSpan_means_no_limit()
    {
        var time = new FakeTimeProvider();
        var pipeline = Pipeline(time, System.Threading.Timeout.InfiniteTimeSpan);
 
        var pending = pipeline.ExecuteAsync(async ct => { await Task.Delay(TimeSpan.FromDays(30), time, ct); return 3; }).AsTask();
        time.Advance(TimeSpan.FromDays(30));
 
        Assert.Equal(3, await pending);
    }
 
    [Fact]
    public async Task Sync_Execute_times_out_too()
    {
        var time = new FakeTimeProvider();
        var pipeline = Pipeline(time, TimeSpan.FromSeconds(5));
        var started = false;
 
        var running = Task.Run(() => pipeline.Execute<int>(ct =>
        {
            started = true;
            ct.WaitHandle.WaitOne();                    // blocks until the timeout cancels the token
            ct.ThrowIfCancellationRequested();
            return 1;
        }));
        await TestSupport.WaitUntilAsync(() => started);
        time.Advance(TimeSpan.FromSeconds(5));
 
        await Assert.ThrowsAsync<TimeoutRejectedException>(() => running);
    }
 
    [Fact]
    public void Invalid_timeouts_are_rejected_when_added()
    {
        var builder = new ResiliencePipelineBuilder();
        Assert.Throws<ArgumentOutOfRangeException>(() => builder.AddTimeout(TimeSpan.Zero));
        Assert.Throws<ArgumentOutOfRangeException>(() => builder.AddTimeout(TimeSpan.FromSeconds(-1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => builder.AddTimeout(TimeSpan.FromMilliseconds(int.MaxValue + 1L)));
        Assert.Throws<ArgumentNullException>(() => builder.AddTimeout((TimeoutOptions)null!));
        builder.AddTimeout(TimeSpan.FromMilliseconds(int.MaxValue));        // the largest accepted value
        builder.AddTimeout(System.Threading.Timeout.InfiniteTimeSpan);
    }
 
    [Fact]
    public async Task Options_are_copied_when_the_strategy_is_added()
    {
        var time = new FakeTimeProvider();
        var options = new TimeoutOptions { Timeout = TimeSpan.FromSeconds(5) };
        var pipeline = new ResiliencePipelineBuilder { TimeProvider = time }.AddTimeout(options).Build();
        options.Timeout = TimeSpan.FromHours(1);
 
        var pending = pipeline.ExecuteAsync(Hang).AsTask();
        time.Advance(TimeSpan.FromSeconds(5));
 
        await Assert.ThrowsAsync<TimeoutRejectedException>(() => pending);
    }
 
    [Fact]
    public void TimeoutRejectedException_exposes_the_limit_and_the_cause()
    {
        var inner = new OperationCanceledException();
        var ex = new TimeoutRejectedException(TimeSpan.FromSeconds(3), inner);
 
        Assert.Equal(TimeSpan.FromSeconds(3), ex.Timeout);
        Assert.Same(inner, ex.InnerException);
        Assert.Contains("00:00:03", ex.Message);
        Assert.Null(new TimeoutRejectedException(TimeSpan.FromSeconds(1)).InnerException);
    }
}
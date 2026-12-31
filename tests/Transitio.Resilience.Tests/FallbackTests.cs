using Microsoft.Extensions.Time.Testing;
 
namespace Transitio.Resilience.Tests;
 
public class FallbackTests
{
    private static ValueTask<T> Value<T>(T value) => new(value);
 
    private static ResiliencePipeline With<T>(Action<FallbackOptions<T>> configure, FakeTimeProvider? time = null)
    {
        var options = new FallbackOptions<T> { FallbackAction = (_, _) => Value(default(T)!) };
        configure(options);
        return new ResiliencePipelineBuilder { TimeProvider = time ?? new FakeTimeProvider() }.AddFallback(options).Build();
    }
 
    [Fact]
    public async Task A_failing_call_returns_the_fallback_value()
    {
        var pipeline = new ResiliencePipelineBuilder().AddFallbackValue("cached").Build();
 
        var result = await pipeline.ExecuteAsync<string>(ct => throw new InvalidOperationException("down"));
 
        Assert.Equal("cached", result);
    }
 
    [Fact]
    public async Task A_successful_call_is_untouched_and_the_fallback_does_not_run()
    {
        var fallbackRuns = 0;
        var pipeline = new ResiliencePipelineBuilder().AddFallback<string>((_, _) => { fallbackRuns++; return Value("fallback"); }).Build();
 
        Assert.Equal("real", await pipeline.ExecuteAsync(ct => Value("real")));
        Assert.Equal(0, fallbackRuns);
    }
 
    [Fact]
    public async Task The_fallback_action_receives_the_failed_outcome_and_the_token()
    {
        using var cts = new CancellationTokenSource();
        Outcome seen = default;
        CancellationToken seenToken = default;
        var boom = new InvalidOperationException("boom");
        var pipeline = new ResiliencePipelineBuilder().AddFallback<int>(async (outcome, ct) =>
        {
            seen = outcome;
            seenToken = ct;
            await Task.Yield();
            return -1;
        }).Build();
 
        var result = await pipeline.ExecuteAsync<int>(ct => throw boom, cts.Token);
 
        Assert.Equal(-1, result);
        Assert.Same(boom, seen.Exception);
        Assert.Equal(cts.Token, seenToken);
    }
 
    [Fact]
    public async Task Caller_cancellation_never_triggers_the_fallback()
    {
        var fallbackRuns = 0;
        using var cts = new CancellationTokenSource();
        var pipeline = new ResiliencePipelineBuilder().AddFallback<int>((_, _) => { fallbackRuns++; return Value(0); }).Build();
 
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
            await pipeline.ExecuteAsync<int>(ct => { cts.Cancel(); ct.ThrowIfCancellationRequested(); return Value(1); }, cts.Token));
 
        Assert.Equal(0, fallbackRuns);
    }
 
    [Fact]
    public async Task A_cancellation_from_another_source_is_an_ordinary_failure_and_falls_back()
    {
        var pipeline = new ResiliencePipelineBuilder().AddFallbackValue(5).Build();
 
        Assert.Equal(5, await pipeline.ExecuteAsync<int>(ct => throw new OperationCanceledException("inner")));
    }
 
    [Fact]
    public async Task Handle_limits_the_fallback_to_the_given_exception_and_others_propagate_unchanged()
    {
        var pipeline = With<int>(o => { o.FallbackAction = (_, _) => Value(-1); o.Handle<TimeoutException>(); });
 
        Assert.Equal(-1, await pipeline.ExecuteAsync<int>(ct => throw new TimeoutException()));
 
        var other = new ArgumentException("not handled");
        var thrown = await Assert.ThrowsAsync<ArgumentException>(async () => await pipeline.ExecuteAsync<int>(ct => throw other));
        Assert.Same(other, thrown);
    }
 
    [Fact]
    public async Task HandleResult_replaces_an_unacceptable_result_but_not_exceptions_unless_asked()
    {
        var resultOnly = With<int>(o => { o.FallbackAction = (_, _) => Value(100); o.HandleResult<int>(r => r < 0); });
        Assert.Equal(100, await resultOnly.ExecuteAsync(ct => Value(-5)));
        Assert.Equal(7, await resultOnly.ExecuteAsync(ct => Value(7)));
        await Assert.ThrowsAsync<InvalidOperationException>(async () => await resultOnly.ExecuteAsync<int>(ct => throw new InvalidOperationException()));
 
        var both = With<int>(o => { o.FallbackAction = (_, _) => Value(100); o.HandleResult<int>(r => r < 0).Handle<Exception>(); });
        Assert.Equal(100, await both.ExecuteAsync<int>(ct => throw new InvalidOperationException()));
    }
 
    [Fact]
    public async Task A_null_result_can_be_replaced_and_a_null_fallback_value_is_allowed()
    {
        var replace = With<string?>(o => { o.FallbackAction = (_, _) => Value<string?>("default"); o.HandleResult<string?>(s => s is null); });
        Assert.Equal("default", await replace.ExecuteAsync(ct => Value<string?>(null)));
 
        var nullFallback = new ResiliencePipelineBuilder().AddFallbackValue<string?>(null).Build();
        Assert.Null(await nullFallback.ExecuteAsync<string?>(ct => throw new InvalidOperationException()));
    }
 
    [Fact]
    public async Task Calls_with_another_result_type_pass_through_untouched()
    {
        var pipeline = new ResiliencePipelineBuilder().AddFallbackValue("text").Build();
        var boom = new InvalidOperationException("int call");
 
        var thrown = await Assert.ThrowsAsync<InvalidOperationException>(async () => await pipeline.ExecuteAsync<int>(ct => throw boom));
        Assert.Same(boom, thrown);
        await Assert.ThrowsAsync<InvalidOperationException>(async () => await pipeline.ExecuteAsync(ct => throw new InvalidOperationException()));   // no result at all
        Assert.Equal(3, await pipeline.ExecuteAsync(ct => Value(3)));
    }
 
    [Fact]
    public async Task OnFallback_runs_before_the_fallback_action_with_the_outcome()
    {
        var order = new List<string>();
        Outcome seen = default;
        var pipeline = With<int>(o =>
        {
            o.OnFallback = a => { order.Add("on"); seen = a.Outcome; };
            o.FallbackAction = (_, _) => { order.Add("action"); return Value(1); };
        });
 
        await pipeline.ExecuteAsync<int>(ct => throw new FormatException());
 
        Assert.Equal(new[] { "on", "action" }, order);
        Assert.IsType<FormatException>(seen.Exception);
    }
 
    [Fact]
    public async Task An_exception_from_the_fallback_action_propagates_unwrapped()
    {
        var pipeline = new ResiliencePipelineBuilder().AddFallback<int>((_, _) => throw new FormatException("fallback failed")).Build();
 
        await Assert.ThrowsAsync<FormatException>(async () => await pipeline.ExecuteAsync<int>(ct => throw new InvalidOperationException()));
    }
 
    [Fact]
    public async Task An_exception_from_ShouldHandle_propagates_and_is_not_mistaken_for_a_failed_call()
    {
        var predicateCalls = 0;
        var fallbackRuns = 0;
        var pipeline = With<int>(o =>
        {
            o.FallbackAction = (_, _) => { fallbackRuns++; return Value(0); };
            o.ShouldHandle = _ => { predicateCalls++; throw new FormatException("predicate bug"); };
        });
 
        await Assert.ThrowsAsync<FormatException>(async () => await pipeline.ExecuteAsync(ct => Value(1)));
 
        Assert.Equal(1, predicateCalls);
        Assert.Equal(0, fallbackRuns);
    }
 
    [Fact]
    public async Task Fallback_outside_a_retry_runs_once_the_retries_are_exhausted()
    {
        var time = new FakeTimeProvider();
        var calls = 0;
        var pipeline = new ResiliencePipelineBuilder { TimeProvider = time }
            .AddFallbackValue("fallback")
            .AddRetry(o => { o.MaxRetryAttempts = 2; o.Delay = TimeSpan.FromSeconds(1); })
            .Build();
 
        var result = await TestSupport.DriveAsync(time, pipeline.ExecuteAsync<string>(ct => { calls++; throw new InvalidOperationException(); }));
 
        Assert.Equal("fallback", result);
        Assert.Equal(3, calls);
    }
 
    [Fact]
    public async Task Fallback_inside_a_retry_hides_the_failure_so_nothing_is_retried()
    {
        var time = new FakeTimeProvider();
        var calls = 0;
        var pipeline = new ResiliencePipelineBuilder { TimeProvider = time }
            .AddRetry(o => o.MaxRetryAttempts = 3)
            .AddFallbackValue("fallback")
            .Build();
 
        var result = await pipeline.ExecuteAsync<string>(ct => { calls++; throw new InvalidOperationException(); });
 
        Assert.Equal("fallback", result);
        Assert.Equal(1, calls);
    }
 
    [Fact]
    public async Task Fallback_outside_a_timeout_handles_the_timeout()
    {
        var time = new FakeTimeProvider();
        var pipeline = new ResiliencePipelineBuilder { TimeProvider = time }
            .AddFallback<string>((outcome, _) => Value(outcome.Exception is TimeoutRejectedException ? "timed out" : "other"))
            .AddTimeout(TimeSpan.FromSeconds(5))
            .Build();
 
        var pending = pipeline.ExecuteAsync<string>(async ct => { await Task.Delay(System.Threading.Timeout.InfiniteTimeSpan, ct); return "late"; }).AsTask();
        time.Advance(TimeSpan.FromSeconds(5));
 
        Assert.Equal("timed out", await pending);
    }
 
    [Fact]
    public void Sync_Execute_uses_the_fallback()
    {
        var pipeline = new ResiliencePipelineBuilder().AddFallbackValue(9).Build();
 
        Assert.Equal(9, pipeline.Execute<int>(ct => throw new InvalidOperationException()));
        Assert.Equal(4, pipeline.Execute(ct => 4));
    }
 
    [Fact]
    public void Options_are_copied_and_a_missing_action_is_rejected()
    {
        var options = new FallbackOptions<int> { FallbackAction = (_, _) => Value(1) };
        var pipeline = new ResiliencePipelineBuilder().AddFallback(options).Build();
        options.FallbackAction = (_, _) => Value(2);
 
        Assert.Equal(1, pipeline.Execute<int>(ct => throw new InvalidOperationException()));
        Assert.Throws<ArgumentException>(() => new ResiliencePipelineBuilder().AddFallback(new FallbackOptions<int>()));
        Assert.Throws<ArgumentNullException>(() => new ResiliencePipelineBuilder().AddFallback((FallbackOptions<int>)null!));
        Assert.Throws<ArgumentNullException>(() => new ResiliencePipelineBuilder().AddFallback((Func<Outcome, CancellationToken, ValueTask<int>>)null!));
    }
}
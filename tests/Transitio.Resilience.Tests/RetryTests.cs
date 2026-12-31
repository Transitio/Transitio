using Microsoft.Extensions.Time.Testing;
 
namespace Transitio.Resilience.Tests;
 
public class RetryTests
{
    private static ResiliencePipeline Pipeline(FakeTimeProvider time, Action<RetryOptions> configure)
        => new ResiliencePipelineBuilder { TimeProvider = time }.AddRetry(configure).Build();
 
    private static ValueTask<T> Value<T>(T value) => new(value);
 
    [Fact]
    public async Task Success_on_first_try_runs_once_without_waiting()
    {
        var time = new FakeTimeProvider();
        var calls = 0;
        var retries = 0;
        var pipeline = Pipeline(time, o => o.OnRetry = _ => retries++);
 
        var result = await pipeline.ExecuteAsync(ct => { calls++; return Value(42); });
 
        Assert.Equal(42, result);
        Assert.Equal(1, calls);
        Assert.Equal(0, retries);
    }
 
    [Fact]
    public async Task Transient_failures_are_retried_until_success()
    {
        var time = new FakeTimeProvider();
        var calls = 0;
        var pipeline = Pipeline(time, o => o.MaxRetryAttempts = 3);
 
        var result = await TestSupport.DriveAsync(time, pipeline.ExecuteAsync(ct =>
        {
            calls++;
            return calls < 3 ? throw new InvalidOperationException("transient") : Value("ok");
        }));
 
        Assert.Equal("ok", result);
        Assert.Equal(3, calls);
    }
 
    [Fact]
    public async Task Exhausted_retries_rethrow_the_last_exception_unwrapped()
    {
        var time = new FakeTimeProvider();
        var calls = 0;
        var thrown = new List<Exception>();
        var pipeline = Pipeline(time, o => o.MaxRetryAttempts = 2);
 
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await TestSupport.DriveAsync(time, pipeline.ExecuteAsync<int>(ct =>
            {
                calls++;
                var e = new InvalidOperationException("attempt " + calls);
                thrown.Add(e);
                throw e;
            })));
 
        Assert.Equal(3, calls);                 // 1 + MaxRetryAttempts
        Assert.Same(thrown[^1], ex);            // the last one, not a wrapper
        Assert.Equal("attempt 3", ex.Message);
    }
 
    [Fact]
    public async Task Zero_retries_means_a_single_attempt()
    {
        var time = new FakeTimeProvider();
        var calls = 0;
        var pipeline = Pipeline(time, o => o.MaxRetryAttempts = 0);
 
        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await pipeline.ExecuteAsync<int>(ct => { calls++; throw new InvalidOperationException(); }));
 
        Assert.Equal(1, calls);
    }
 
    [Theory]
    [InlineData(BackoffType.Constant, new[] { 1000, 1000, 1000, 1000 })]
    [InlineData(BackoffType.Linear, new[] { 1000, 2000, 3000, 4000 })]
    [InlineData(BackoffType.Exponential, new[] { 1000, 2000, 4000, 8000 })]
    public async Task Backoff_produces_the_expected_delays(BackoffType type, int[] expectedMs)
    {
        var time = new FakeTimeProvider();
        var delays = new List<TimeSpan>();
        var pipeline = Pipeline(time, o =>
        {
            o.MaxRetryAttempts = 4;
            o.Delay = TimeSpan.FromSeconds(1);
            o.BackoffType = type;
            o.OnRetry = a => delays.Add(a.Delay);
        });
 
        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await TestSupport.DriveAsync(time, pipeline.ExecuteAsync<int>(ct => throw new InvalidOperationException())));
 
        Assert.Equal(expectedMs.Select(ms => TimeSpan.FromMilliseconds(ms)), delays);
    }
 
    [Fact]
    public async Task MaxDelay_caps_the_computed_delay()
    {
        var time = new FakeTimeProvider();
        var delays = new List<TimeSpan>();
        var pipeline = Pipeline(time, o =>
        {
            o.MaxRetryAttempts = 4;
            o.Delay = TimeSpan.FromSeconds(1);
            o.BackoffType = BackoffType.Exponential;
            o.MaxDelay = TimeSpan.FromSeconds(3);
            o.OnRetry = a => delays.Add(a.Delay);
        });
 
        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await TestSupport.DriveAsync(time, pipeline.ExecuteAsync<int>(ct => throw new InvalidOperationException())));
 
        Assert.Equal(new[] { 1, 2, 3, 3 }.Select(s => TimeSpan.FromSeconds(s)), delays);
    }
 
    [Fact]
    public async Task A_huge_exponential_delay_does_not_overflow()
    {
        var time = new FakeTimeProvider();
        var delays = new List<TimeSpan>();
        var pipeline = Pipeline(time, o =>
        {
            o.MaxRetryAttempts = 80;
            o.Delay = TimeSpan.FromSeconds(1);
            o.BackoffType = BackoffType.Exponential;
            o.MaxDelay = TimeSpan.FromMinutes(1);
            o.OnRetry = a => delays.Add(a.Delay);
        });
 
        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await TestSupport.DriveAsync(time, pipeline.ExecuteAsync<int>(ct => throw new InvalidOperationException())));
 
        Assert.Equal(80, delays.Count);
        Assert.All(delays, d => Assert.InRange(d, TimeSpan.FromSeconds(1), TimeSpan.FromMinutes(1)));
        Assert.Equal(TimeSpan.FromMinutes(1), delays[^1]);
    }
 
    [Fact]
    public async Task Without_MaxDelay_the_delay_is_limited_to_what_Task_Delay_accepts()
    {
        var time = new FakeTimeProvider();
        var delays = new List<TimeSpan>();
        var pipeline = Pipeline(time, o =>
        {
            o.MaxRetryAttempts = 60;
            o.Delay = TimeSpan.FromSeconds(1);
            o.BackoffType = BackoffType.Exponential;
            o.OnRetry = a => delays.Add(a.Delay);
        });
 
        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await TestSupport.DriveAsync(time, pipeline.ExecuteAsync<int>(ct => throw new InvalidOperationException())));
 
        Assert.Equal(60, delays.Count);
        Assert.Equal(TimeSpan.FromMilliseconds(int.MaxValue), delays[^1]);
        Assert.All(delays, d => Assert.True(d > TimeSpan.Zero && d <= TimeSpan.FromMilliseconds(int.MaxValue)));
    }
 
    [Fact]
    public async Task An_exception_thrown_after_the_caller_cancelled_propagates_as_is()
    {
        var time = new FakeTimeProvider();
        var calls = 0;
        using var cts = new CancellationTokenSource();
        var pipeline = Pipeline(time, o => o.MaxRetryAttempts = 3);
 
        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await pipeline.ExecuteAsync<int>(ct =>
            {
                calls++;
                cts.Cancel();
                throw new InvalidOperationException("original failure");
            }, cts.Token));
 
        Assert.Equal(1, calls);
    }
 
    [Theory]
    [InlineData(0.0, 500)]      // factor 0.5
    [InlineData(0.5, 1000)]     // factor 1.0
    [InlineData(0.999, 1499)]   // factor just below 1.5
    public async Task Jitter_scales_the_delay_between_half_and_one_and_a_half(double random, int expectedMs)
    {
        var time = new FakeTimeProvider();
        TimeSpan delay = default;
        var pipeline = Pipeline(time, o =>
        {
            o.MaxRetryAttempts = 1;
            o.Delay = TimeSpan.FromSeconds(1);
            o.UseJitter = true;
            o.RandomSource = () => random;
            o.OnRetry = a => delay = a.Delay;
        });
 
        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await TestSupport.DriveAsync(time, pipeline.ExecuteAsync<int>(ct => throw new InvalidOperationException())));
 
        Assert.Equal(expectedMs, (int)delay.TotalMilliseconds);
    }
 
    [Fact]
    public async Task Jitter_is_capped_by_MaxDelay()
    {
        var time = new FakeTimeProvider();
        TimeSpan delay = default;
        var pipeline = Pipeline(time, o =>
        {
            o.MaxRetryAttempts = 1;
            o.Delay = TimeSpan.FromSeconds(1);
            o.UseJitter = true;
            o.RandomSource = () => 0.999;
            o.MaxDelay = TimeSpan.FromMilliseconds(1200);
            o.OnRetry = a => delay = a.Delay;
        });
 
        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await TestSupport.DriveAsync(time, pipeline.ExecuteAsync<int>(ct => throw new InvalidOperationException())));
 
        Assert.Equal(TimeSpan.FromMilliseconds(1200), delay);
    }
 
    [Fact]
    public async Task DelayGenerator_overrides_the_delay_and_null_keeps_the_default()
    {
        var time = new FakeTimeProvider();
        var delays = new List<TimeSpan>();
        var contexts = new List<RetryDelayContext>();
        var pipeline = Pipeline(time, o =>
        {
            o.MaxRetryAttempts = 3;
            o.Delay = TimeSpan.FromSeconds(1);
            o.DelayGenerator = c =>
            {
                contexts.Add(c);
                return c.RetryNumber switch { 1 => TimeSpan.FromSeconds(7), 2 => null, _ => TimeSpan.FromSeconds(-5) };
            };
            o.OnRetry = a => delays.Add(a.Delay);
        });
 
        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await TestSupport.DriveAsync(time, pipeline.ExecuteAsync<int>(ct => throw new InvalidOperationException())));
 
        Assert.Equal(new[] { TimeSpan.FromSeconds(7), TimeSpan.FromSeconds(1), TimeSpan.Zero }, delays);
        Assert.Equal(new[] { 1, 2, 3 }, contexts.Select(c => c.RetryNumber));
        Assert.All(contexts, c => Assert.IsType<InvalidOperationException>(c.Outcome.Exception));
    }
 
    [Fact]
    public async Task The_next_attempt_waits_for_exactly_the_delay()
    {
        var time = new FakeTimeProvider();
        var calls = 0;
        var pipeline = Pipeline(time, o => { o.MaxRetryAttempts = 1; o.Delay = TimeSpan.FromSeconds(5); });
 
        var pending = pipeline.ExecuteAsync(ct => { calls++; return calls == 1 ? throw new InvalidOperationException() : Value(calls); });
 
        Assert.Equal(1, calls);
        time.Advance(TimeSpan.FromMilliseconds(4999));
        await TestSupport.SettleAsync();
        Assert.Equal(1, calls);                 // one millisecond short: still waiting
 
        time.Advance(TimeSpan.FromMilliseconds(1));
        Assert.Equal(2, await pending);
        Assert.Equal(2, calls);
    }
 
    [Fact]
    public async Task Cancellation_requested_by_the_caller_is_never_retried()
    {
        var time = new FakeTimeProvider();
        var calls = 0;
        using var cts = new CancellationTokenSource();
        var pipeline = Pipeline(time, o => o.MaxRetryAttempts = 5);
 
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
            await pipeline.ExecuteAsync<int>(ct =>
            {
                calls++;
                cts.Cancel();
                ct.ThrowIfCancellationRequested();
                return Value(1);
            }, cts.Token));
 
        Assert.Equal(1, calls);
    }
 
    [Fact]
    public async Task Cancelled_before_the_call_never_runs_the_action()
    {
        var time = new FakeTimeProvider();
        var calls = 0;
        var pipeline = Pipeline(time, _ => { });
 
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
            await pipeline.ExecuteAsync(ct => { calls++; return Value(1); }, new CancellationToken(true)));
 
        Assert.Equal(0, calls);
    }
 
    [Fact]
    public async Task An_OperationCanceledException_from_another_source_is_retried()
    {
        var time = new FakeTimeProvider();
        var calls = 0;
        var pipeline = Pipeline(time, o => o.MaxRetryAttempts = 2);
 
        var result = await TestSupport.DriveAsync(time, pipeline.ExecuteAsync(ct =>
        {
            calls++;
            return calls == 1 ? throw new OperationCanceledException("inner timeout") : Value("ok");
        }));
 
        Assert.Equal("ok", result);
        Assert.Equal(2, calls);
    }
 
    [Fact]
    public async Task Cancelling_during_the_delay_stops_the_retry()
    {
        var time = new FakeTimeProvider();
        var calls = 0;
        using var cts = new CancellationTokenSource();
        var pipeline = Pipeline(time, o => { o.MaxRetryAttempts = 3; o.Delay = TimeSpan.FromSeconds(30); });
 
        var pending = pipeline.ExecuteAsync<int>(ct => { calls++; throw new InvalidOperationException(); }, cts.Token).AsTask();
        Assert.Equal(1, calls);
 
        cts.Cancel();
 
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
        time.Advance(TimeSpan.FromMinutes(5));
        Assert.Equal(1, calls);
    }
 
    [Fact]
    public async Task Handle_limits_retries_to_the_given_exception_type()
    {
        var time = new FakeTimeProvider();
        var calls = 0;
        var pipeline = Pipeline(time, o => o.Handle<TimeoutException>());
 
        var ex = await Assert.ThrowsAsync<ArgumentException>(async () =>
            await TestSupport.DriveAsync(time, pipeline.ExecuteAsync<int>(ct =>
            {
                calls++;
                throw calls == 1 ? new TimeoutException() : new ArgumentException();
            })));
 
        Assert.Equal(2, calls);     // the TimeoutException was retried, the ArgumentException ended it
        Assert.NotNull(ex);
    }
 
    [Fact]
    public async Task Handle_with_a_filter_and_several_handles_combine_with_or()
    {
        var time = new FakeTimeProvider();
        var calls = 0;
        var pipeline = Pipeline(time, o => o
            .Handle<InvalidOperationException>(e => e.Message == "again")
            .Handle<TimeoutException>());
 
        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await TestSupport.DriveAsync(time, pipeline.ExecuteAsync<int>(ct =>
            {
                calls++;
                throw calls switch
                {
                    1 => new InvalidOperationException("again"),
                    2 => new TimeoutException(),
                    _ => new InvalidOperationException("stop"),
                };
            })));
 
        Assert.Equal(3, calls);
    }
 
    [Fact]
    public async Task HandleResult_retries_a_matching_result_and_returns_the_last_one_when_exhausted()
    {
        var time = new FakeTimeProvider();
        var calls = 0;
        var pipeline = Pipeline(time, o => { o.MaxRetryAttempts = 2; o.HandleResult<int>(r => r < 0); });
 
        var result = await TestSupport.DriveAsync(time, pipeline.ExecuteAsync(ct => { calls++; return Value(-calls); }));
 
        Assert.Equal(3, calls);
        Assert.Equal(-3, result);       // exhausted: the last result is returned, not an exception
    }
 
    [Fact]
    public async Task HandleResult_stops_as_soon_as_the_result_is_acceptable()
    {
        var time = new FakeTimeProvider();
        var calls = 0;
        var pipeline = Pipeline(time, o => o.HandleResult<string>(r => r == "busy"));
 
        var result = await TestSupport.DriveAsync(time, pipeline.ExecuteAsync(ct => { calls++; return Value(calls < 3 ? "busy" : "done"); }));
 
        Assert.Equal("done", result);
        Assert.Equal(3, calls);
    }
 
    [Fact]
    public async Task HandleResult_alone_does_not_retry_exceptions_but_Handle_Exception_adds_them_back()
    {
        var time = new FakeTimeProvider();
        var calls = 0;
        var resultOnly = Pipeline(time, o => o.HandleResult<int>(r => r < 0));
        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await resultOnly.ExecuteAsync<int>(ct => { calls++; throw new InvalidOperationException(); }));
        Assert.Equal(1, calls);
 
        calls = 0;
        var both = Pipeline(time, o => o.HandleResult<int>(r => r < 0).Handle<Exception>());
        var result = await TestSupport.DriveAsync(time, both.ExecuteAsync(ct =>
        {
            calls++;
            return calls switch { 1 => throw new InvalidOperationException(), 2 => Value(-1), _ => Value(7) };
        }));
        Assert.Equal(7, result);
        Assert.Equal(3, calls);
    }
 
    [Fact]
    public async Task HandleResult_can_retry_on_a_null_result()
    {
        var time = new FakeTimeProvider();
        var calls = 0;
        var pipeline = Pipeline(time, o => { o.MaxRetryAttempts = 5; o.HandleResult<string?>(s => s is null); });
 
        var result = await TestSupport.DriveAsync(time, pipeline.ExecuteAsync(ct => Value(++calls < 3 ? (string?)null : "found")));
 
        Assert.Equal("found", result);
        Assert.Equal(3, calls);
    }
 
    [Fact]
    public void Outcome_reads_a_null_result_as_null_for_nullable_types_only()
    {
        var nullResult = Outcome.FromResult(null);
 
        Assert.True(nullResult.TryGetResult<string>(out var text));
        Assert.Null(text);
        Assert.True(nullResult.TryGetResult<int?>(out var maybe));
        Assert.Null(maybe);
        Assert.False(nullResult.TryGetResult<int>(out _));          // a null cannot be an int
        Assert.False(Outcome.FromException(new Exception()).TryGetResult<string>(out _));
    }
 
    [Fact]
    public void A_null_action_to_the_non_generic_ExecuteAsync_throws_immediately()
    {
        Assert.Throws<ArgumentNullException>(() => ResiliencePipeline.Empty.ExecuteAsync((Func<CancellationToken, ValueTask>)null!));
    }
 
    [Fact]
    public async Task OnRetry_reports_each_retry_but_not_the_final_failure()
    {
        var time = new FakeTimeProvider();
        var seen = new List<(int Number, string? Message)>();
        var pipeline = Pipeline(time, o =>
        {
            o.MaxRetryAttempts = 2;
            o.OnRetry = a => seen.Add((a.RetryNumber, a.Outcome.Exception?.Message));
        });
        var calls = 0;
 
        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await TestSupport.DriveAsync(time, pipeline.ExecuteAsync<int>(ct => throw new InvalidOperationException("boom " + ++calls))));
 
        Assert.Equal(new[] { (1, (string?)"boom 1"), (2, "boom 2") }, seen);
    }
 
    [Fact]
    public async Task An_exception_thrown_by_ShouldHandle_propagates_and_is_not_retried()
    {
        var time = new FakeTimeProvider();
        var calls = 0;
        var pipeline = Pipeline(time, o => o.ShouldHandle = _ => throw new FormatException("predicate bug"));
 
        await Assert.ThrowsAsync<FormatException>(async () =>
            await pipeline.ExecuteAsync<int>(ct => { calls++; throw new InvalidOperationException(); }));
 
        Assert.Equal(1, calls);
    }
 
    [Fact]
    public async Task An_exception_thrown_by_ShouldHandle_for_a_result_is_not_mistaken_for_a_failed_attempt()
    {
        var time = new FakeTimeProvider();
        var calls = 0;
        var predicateCalls = 0;
        var pipeline = Pipeline(time, o => o.ShouldHandle = _ => { predicateCalls++; throw new FormatException("predicate bug"); });
 
        await Assert.ThrowsAsync<FormatException>(async () => await pipeline.ExecuteAsync(ct => { calls++; return Value(1); }));
 
        Assert.Equal(1, calls);
        Assert.Equal(1, predicateCalls);    // not asked a second time as if the attempt had thrown
    }
 
    [Fact]
    public async Task Non_generic_and_state_overloads_run_through_the_same_strategy()
    {
        var time = new FakeTimeProvider();
        var pipeline = Pipeline(time, o => o.MaxRetryAttempts = 2);
 
        var calls = 0;
        await TestSupport.DriveAsync(time, pipeline.ExecuteAsync(ct =>
        {
            calls++;
            if (calls < 2) { throw new InvalidOperationException(); }
            return default;
        }).AsTask());
        Assert.Equal(2, calls);
 
        var stateCalls = 0;
        var result = await TestSupport.DriveAsync(time, pipeline.ExecuteAsync("payload", (s, ct) =>
        {
            stateCalls++;
            return stateCalls < 2 ? throw new InvalidOperationException() : Value(s + "!");
        }));
        Assert.Equal("payload!", result);
    }
 
    [Fact]
    public async Task Sync_Execute_waits_the_same_delays_and_returns_the_result()
    {
        var time = new FakeTimeProvider();
        var calls = 0;
        var pipeline = Pipeline(time, o => { o.MaxRetryAttempts = 2; o.Delay = TimeSpan.FromSeconds(10); });
 
        var running = Task.Run(() => pipeline.Execute(ct =>
        {
            calls++;
            return calls < 3 ? throw new InvalidOperationException() : "done";
        }));
 
        await TestSupport.WaitUntilAsync(() => calls == 1);
        await TestSupport.SettleAsync();
        Assert.Equal(1, calls);                 // blocked on the 10 s delay, not spinning
        await TestSupport.DriveAsync(time, running);
 
        Assert.Equal("done", await running);
        Assert.Equal(3, calls);
    }
 
    [Fact]
    public async Task Sync_Execute_without_a_result_and_with_state_work()
    {
        var time = new FakeTimeProvider();
        var pipeline = Pipeline(time, o => o.MaxRetryAttempts = 1);
        var calls = 0;
 
        var voidRun = Task.Run(() => pipeline.Execute(ct => { if (++calls == 1) { throw new InvalidOperationException(); } }));
        await TestSupport.DriveAsync(time, voidRun);
        Assert.Equal(2, calls);
 
        Assert.Equal(6, pipeline.Execute(3, (s, ct) => s * 2));
    }
 
    [Fact]
    public async Task Sync_Execute_honors_the_token_during_the_delay()
    {
        var time = new FakeTimeProvider();
        using var cts = new CancellationTokenSource();
        var calls = 0;
        var pipeline = Pipeline(time, o => { o.MaxRetryAttempts = 2; o.Delay = TimeSpan.FromMinutes(1); });
 
        var running = Task.Run(() => pipeline.Execute<int>(ct => { calls++; throw new InvalidOperationException(); }, cts.Token));
        await TestSupport.WaitUntilAsync(() => calls == 1);
        await TestSupport.SettleAsync();
        cts.Cancel();
 
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => running);
        Assert.Equal(1, calls);
    }
 
    [Fact]
    public async Task Each_pipeline_call_counts_its_own_retries()
    {
        var time = new FakeTimeProvider();
        var pipeline = Pipeline(time, o => o.MaxRetryAttempts = 1);
 
        for (var i = 0; i < 3; i++)
        {
            var calls = 0;
            await TestSupport.DriveAsync(time, pipeline.ExecuteAsync(ct => { calls++; return calls < 2 ? throw new InvalidOperationException() : Value(calls); }));
            Assert.Equal(2, calls);
        }
    }
 
    [Fact]
    public void Options_are_copied_when_the_strategy_is_added()
    {
        var options = new RetryOptions { MaxRetryAttempts = 1, Delay = TimeSpan.Zero };
        var time = new FakeTimeProvider();
        var pipeline = new ResiliencePipelineBuilder { TimeProvider = time }.AddRetry(options).Build();
        options.MaxRetryAttempts = 10;
 
        var calls = 0;
        Assert.Throws<InvalidOperationException>(() => pipeline.Execute<int>(ct => { calls++; throw new InvalidOperationException(); }));
 
        Assert.Equal(2, calls);
    }
 
    [Fact]
    public void Invalid_options_are_rejected_when_added()
    {
        var builder = new ResiliencePipelineBuilder();
        Assert.Throws<ArgumentOutOfRangeException>(() => builder.AddRetry(o => o.MaxRetryAttempts = -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => builder.AddRetry(o => o.Delay = TimeSpan.FromSeconds(-1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => builder.AddRetry(o => o.MaxDelay = TimeSpan.FromSeconds(-1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => builder.AddRetry(o => o.BackoffType = (BackoffType)99));
        Assert.Throws<ArgumentNullException>(() => builder.AddRetry((RetryOptions)null!));
        Assert.Throws<ArgumentNullException>(() => builder.AddRetry((Action<RetryOptions>)null!));
    }
 
    [Fact]
    public async Task Empty_builder_returns_the_no_op_pipeline()
    {
        var pipeline = new ResiliencePipelineBuilder().Build();
 
        Assert.Same(ResiliencePipeline.Empty, pipeline);
        Assert.Equal(5, await pipeline.ExecuteAsync(ct => Value(5)));
        await Assert.ThrowsAsync<InvalidOperationException>(async () => await pipeline.ExecuteAsync<int>(ct => throw new InvalidOperationException()));
    }
 
    [Fact]
    public async Task Null_actions_are_rejected()
    {
        var pipeline = ResiliencePipeline.Empty;
        await Assert.ThrowsAsync<ArgumentNullException>(async () => await pipeline.ExecuteAsync<int>(null!));
        await Assert.ThrowsAsync<ArgumentNullException>(async () => await pipeline.ExecuteAsync((Func<CancellationToken, ValueTask>)null!));
        Assert.Throws<ArgumentNullException>(() => pipeline.Execute<int>(null!));
        Assert.Throws<ArgumentNullException>(() => pipeline.Execute((Action<CancellationToken>)null!));
    }
 
    [Fact]
    public void Outcome_exposes_exception_or_result()
    {
        var failed = Outcome.FromException(new InvalidOperationException());
        Assert.False(failed.IsSuccess);
        Assert.False(failed.TryGetResult<int>(out _));
 
        var ok = Outcome.FromResult(5);
        Assert.True(ok.IsSuccess);
        Assert.True(ok.TryGetResult<int>(out var number));
        Assert.Equal(5, number);
        Assert.False(ok.TryGetResult<string>(out _));
        Assert.Throws<ArgumentNullException>(() => Outcome.FromException(null!));
    }
 
    // The other delay tests read the delay OnRetry reports; these check the time the pipeline actually waits on the clock, so a
    // strategy that computed the right delay but slept for a different one is caught.
    private static async Task AssertWaitsAsync(Action<RetryOptions> configure, params TimeSpan[] expectedWaits)
    {
        var time = new TimerCountingTimeProvider();
        var calls = 0;
        var pipeline = Pipeline(time, o => { o.MaxRetryAttempts = expectedWaits.Length; configure(o); });
 
        var pending = pipeline.ExecuteAsync<int>(ct => { calls++; throw new InvalidOperationException(); }).AsTask();
 
        for (var i = 0; i < expectedWaits.Length; i++)
        {
            await TestSupport.WaitUntilAsync(() => time.TimersCreated == i + 1);   // the wait for retry i + 1 is registered
            Assert.Equal(i + 1, calls);
            time.Advance(expectedWaits[i] - TimeSpan.FromMilliseconds(1));
            await TestSupport.SettleAsync();
            Assert.Equal(i + 1, calls);         // one millisecond short of the expected wait: still waiting
 
            time.Advance(TimeSpan.FromMilliseconds(1));
            await TestSupport.WaitUntilAsync(() => calls == i + 2);
        }
 
        await Assert.ThrowsAsync<InvalidOperationException>(() => pending);
    }
 
    [Fact]
    public Task Linear_backoff_waits_for_each_computed_delay() => AssertWaitsAsync(
        o => { o.Delay = TimeSpan.FromSeconds(1); o.BackoffType = BackoffType.Linear; },
        TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(3));
 
    [Fact]
    public Task Exponential_backoff_waits_for_each_computed_delay() => AssertWaitsAsync(
        o => { o.Delay = TimeSpan.FromSeconds(1); o.BackoffType = BackoffType.Exponential; },
        TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(4));
 
    [Fact]
    public Task MaxDelay_caps_the_time_actually_waited() => AssertWaitsAsync(
        o => { o.Delay = TimeSpan.FromSeconds(1); o.BackoffType = BackoffType.Exponential; o.MaxDelay = TimeSpan.FromSeconds(3); },
        TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(3));
 
    [Fact]
    public Task Jitter_changes_the_time_actually_waited() => AssertWaitsAsync(
        o => { o.Delay = TimeSpan.FromSeconds(8); o.UseJitter = true; o.RandomSource = () => 0.25; },   // factor 0.5 + 0.25 = 0.75
        TimeSpan.FromSeconds(6), TimeSpan.FromSeconds(6));
 
    [Fact]
    public Task A_DelayGenerator_delay_is_the_time_actually_waited() => AssertWaitsAsync(
        o =>
        {
            o.Delay = TimeSpan.FromSeconds(1);
            o.DelayGenerator = c => c.RetryNumber == 1 ? TimeSpan.FromSeconds(7) : null;   // null keeps the computed delay
        },
        TimeSpan.FromSeconds(7), TimeSpan.FromSeconds(1));
}
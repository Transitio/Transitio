using Microsoft.Extensions.Time.Testing;
 
namespace Transitio.Resilience.Tests;
 
public class CircuitBreakerTests
{
    private static readonly TimeSpan Break = TimeSpan.FromSeconds(30);
 
    private static ValueTask<int> Ok(CancellationToken ct) => new(1);
 
    private static ValueTask<int> Fail(CancellationToken ct) => throw new InvalidOperationException("down");
 
    private static ResiliencePipeline Pipeline(FakeTimeProvider time, Action<CircuitBreakerOptions>? configure = null, int threshold = 3)
        => new ResiliencePipelineBuilder { TimeProvider = time }
            .AddCircuitBreaker(o =>
            {
                o.FailureThreshold = threshold;
                o.BreakDuration = Break;
                configure?.Invoke(o);
            })
            .Build();
 
    private static async Task FailTimes(ResiliencePipeline pipeline, int times)
    {
        for (var i = 0; i < times; i++)
        {
            await Assert.ThrowsAsync<InvalidOperationException>(async () => await pipeline.ExecuteAsync(Fail));
        }
    }
 
    [Fact]
    public async Task Failures_below_the_threshold_keep_the_circuit_closed_and_a_success_resets_the_count()
    {
        var time = new FakeTimeProvider();
        var controller = new CircuitBreakerController();
        var pipeline = Pipeline(time, o => o.Controller = controller);
 
        await FailTimes(pipeline, 2);
        await pipeline.ExecuteAsync(Ok);                 // resets the count of consecutive failures
        await FailTimes(pipeline, 2);
 
        Assert.Equal(CircuitState.Closed, controller.State);
        await FailTimes(pipeline, 1);                    // third failure in a row
        Assert.Equal(CircuitState.Open, controller.State);
    }
 
    [Fact]
    public async Task The_circuit_opens_at_the_threshold_and_rejects_without_running_the_action()
    {
        var time = new FakeTimeProvider();
        var pipeline = Pipeline(time);
        var calls = 0;
        await FailTimes(pipeline, 3);
 
        time.Advance(TimeSpan.FromSeconds(10));
        var ex = await Assert.ThrowsAsync<CircuitBrokenException>(async () => await pipeline.ExecuteAsync(ct => { calls++; return Ok(ct); }));
 
        Assert.Equal(0, calls);
        Assert.Equal(TimeSpan.FromSeconds(20), ex.RetryAfter);
        Assert.Equal(CircuitState.Open, ex.State);
    }
 
    [Fact]
    public async Task The_failures_themselves_surface_as_the_original_exception()
    {
        var time = new FakeTimeProvider();
        var pipeline = Pipeline(time, threshold: 1);
        var boom = new InvalidOperationException("the real failure");
 
        var thrown = await Assert.ThrowsAsync<InvalidOperationException>(async () => await pipeline.ExecuteAsync<int>(ct => throw boom));
 
        Assert.Same(boom, thrown);
    }
 
    [Fact]
    public async Task A_trial_call_is_allowed_exactly_when_the_break_duration_has_passed()
    {
        var time = new FakeTimeProvider();
        var pipeline = Pipeline(time);
        await FailTimes(pipeline, 3);
 
        time.Advance(Break - TimeSpan.FromMilliseconds(1));
        await Assert.ThrowsAsync<CircuitBrokenException>(async () => await pipeline.ExecuteAsync(Ok));
 
        time.Advance(TimeSpan.FromMilliseconds(1));
        Assert.Equal(1, await pipeline.ExecuteAsync(Ok));        // the trial runs
    }
 
    [Fact]
    public async Task A_successful_trial_closes_the_circuit_and_resets_the_count()
    {
        var time = new FakeTimeProvider();
        var controller = new CircuitBreakerController();
        var pipeline = Pipeline(time, o => o.Controller = controller);
        await FailTimes(pipeline, 3);
        time.Advance(Break);
 
        await pipeline.ExecuteAsync(Ok);
 
        Assert.Equal(CircuitState.Closed, controller.State);
        await FailTimes(pipeline, 2);                            // the count started again from zero
        Assert.Equal(CircuitState.Closed, controller.State);
    }
 
    [Fact]
    public async Task A_failed_trial_reopens_the_circuit_for_a_whole_new_break()
    {
        var time = new FakeTimeProvider();
        var controller = new CircuitBreakerController();
        var pipeline = Pipeline(time, o => o.Controller = controller);
        await FailTimes(pipeline, 3);
        time.Advance(Break);
 
        await Assert.ThrowsAsync<InvalidOperationException>(async () => await pipeline.ExecuteAsync(Fail));   // the trial fails
 
        Assert.Equal(CircuitState.Open, controller.State);
        time.Advance(Break - TimeSpan.FromMilliseconds(1));
        var ex = await Assert.ThrowsAsync<CircuitBrokenException>(async () => await pipeline.ExecuteAsync(Ok));
        Assert.Equal(TimeSpan.FromMilliseconds(1), ex.RetryAfter);
        time.Advance(TimeSpan.FromMilliseconds(1));
        Assert.Equal(1, await pipeline.ExecuteAsync(Ok));
    }
 
    [Fact]
    public async Task Only_one_trial_call_runs_and_others_are_rejected_while_it_is_in_flight()
    {
        var time = new FakeTimeProvider();
        var controller = new CircuitBreakerController();
        var pipeline = Pipeline(time, o => o.Controller = controller);
        await FailTimes(pipeline, 3);
        time.Advance(Break);
        var release = new TaskCompletionSource();
        var trialCalls = 0;
 
        var trial = pipeline.ExecuteAsync(async ct => { trialCalls++; await release.Task; return 5; }).AsTask();
        Assert.Equal(CircuitState.HalfOpen, controller.State);
        var ex = await Assert.ThrowsAsync<CircuitBrokenException>(async () => await pipeline.ExecuteAsync(ct => { trialCalls++; return Ok(ct); }));
        release.SetResult();
 
        Assert.Equal(CircuitState.HalfOpen, ex.State);
        Assert.Equal(TimeSpan.Zero, ex.RetryAfter);
        Assert.Equal(5, await trial);
        Assert.Equal(1, trialCalls);
        Assert.Equal(CircuitState.Closed, controller.State);
    }
 
    [Fact]
    public async Task Exactly_one_of_many_parallel_callers_runs_the_trial()
    {
        for (var round = 0; round < 20; round++)
        {
            var time = new FakeTimeProvider();
            var pipeline = Pipeline(time);
            await FailTimes(pipeline, 3);
            time.Advance(Break);
            var release = new TaskCompletionSource();
            var executed = 0;
            var rejected = 0;
 
            var callers = Enumerable.Range(0, 64).Select(_ => Task.Run(async () =>
            {
                try
                {
                    await pipeline.ExecuteAsync(async ct => { Interlocked.Increment(ref executed); await release.Task; return 1; });
                }
                catch (CircuitBrokenException)
                {
                    Interlocked.Increment(ref rejected);
                }
            })).ToArray();
 
            await TestSupport.WaitUntilAsync(() => Volatile.Read(ref rejected) == 63);
            release.SetResult();
            await Task.WhenAll(callers);
 
            Assert.Equal(1, executed);
            Assert.Equal(63, rejected);
        }
    }
 
    [Fact]
    public async Task Concurrent_failures_open_the_circuit_and_every_call_either_runs_or_is_rejected()
    {
        var time = new FakeTimeProvider();
        var controller = new CircuitBreakerController();
        var pipeline = Pipeline(time, o => o.Controller = controller, threshold: 5);
        var executed = 0;
        var rejected = 0;
        var failed = 0;
 
        await Task.WhenAll(Enumerable.Range(0, 400).Select(_ => Task.Run(async () =>
        {
            try
            {
                await pipeline.ExecuteAsync<int>(async ct => { Interlocked.Increment(ref executed); await Task.Yield(); throw new InvalidOperationException(); });
            }
            catch (CircuitBrokenException)
            {
                Interlocked.Increment(ref rejected);
            }
            catch (InvalidOperationException)
            {
                Interlocked.Increment(ref failed);
            }
        })));
 
        Assert.Equal(CircuitState.Open, controller.State);
        Assert.Equal(400, executed + rejected);
        Assert.Equal(executed, failed);
        Assert.True(executed >= 5);     // calls already in flight when the circuit opened all run: that is expected
        await Assert.ThrowsAsync<CircuitBrokenException>(async () => await pipeline.ExecuteAsync(Ok));
    }
 
    [Fact]
    public async Task Caller_cancellation_counts_as_neither_failure_nor_success()
    {
        var time = new FakeTimeProvider();
        var controller = new CircuitBreakerController();
        var pipeline = Pipeline(time, o => o.Controller = controller, threshold: 2);
 
        for (var i = 0; i < 5; i++)
        {
            using var cts = new CancellationTokenSource();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
                await pipeline.ExecuteAsync<int>(ct => { cts.Cancel(); ct.ThrowIfCancellationRequested(); return Ok(ct); }, cts.Token));
        }
 
        await FailTimes(pipeline, 1);
        Assert.Equal(CircuitState.Closed, controller.State);       // five cancellations did not count; one failure is below 2
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
            await pipeline.ExecuteAsync(Ok, new CancellationToken(true)));
        await FailTimes(pipeline, 1);
        Assert.Equal(CircuitState.Open, controller.State);          // the cancellations did not reset the count either
    }
 
    [Fact]
    public async Task A_cancelled_trial_hands_the_trial_to_the_next_call()
    {
        var time = new FakeTimeProvider();
        var controller = new CircuitBreakerController();
        var pipeline = Pipeline(time, o => o.Controller = controller);
        await FailTimes(pipeline, 3);
        time.Advance(Break);
        using var cts = new CancellationTokenSource();
        var started = new TaskCompletionSource();
 
        var trial = pipeline.ExecuteAsync<int>(async ct => { started.SetResult(); await Task.Delay(System.Threading.Timeout.InfiniteTimeSpan, ct); return 0; }, cts.Token).AsTask();
        await started.Task;
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => trial);
 
        Assert.Equal(CircuitState.HalfOpen, controller.State);      // no verdict: still waiting for a trial
        Assert.Equal(1, await pipeline.ExecuteAsync(Ok));           // so the next call is allowed to be the trial
        Assert.Equal(CircuitState.Closed, controller.State);
    }
 
    [Fact]
    public async Task Handle_counts_only_the_given_exceptions_and_other_outcomes_count_as_successes()
    {
        var time = new FakeTimeProvider();
        var controller = new CircuitBreakerController();
        var pipeline = Pipeline(time, o => { o.Controller = controller; o.Handle<TimeoutException>(); }, threshold: 2);
 
        await Assert.ThrowsAsync<TimeoutException>(async () => await pipeline.ExecuteAsync<int>(ct => throw new TimeoutException()));
        await Assert.ThrowsAsync<ArgumentException>(async () => await pipeline.ExecuteAsync<int>(ct => throw new ArgumentException()));   // not counted; resets
        await Assert.ThrowsAsync<TimeoutException>(async () => await pipeline.ExecuteAsync<int>(ct => throw new TimeoutException()));
 
        Assert.Equal(CircuitState.Closed, controller.State);
        await Assert.ThrowsAsync<TimeoutException>(async () => await pipeline.ExecuteAsync<int>(ct => throw new TimeoutException()));
        Assert.Equal(CircuitState.Open, controller.State);
    }
 
    [Fact]
    public async Task HandleResult_counts_unacceptable_results_but_the_call_still_returns_them()
    {
        var time = new FakeTimeProvider();
        var controller = new CircuitBreakerController();
        var pipeline = Pipeline(time, o => { o.Controller = controller; o.HandleResult<int>(r => r >= 500); }, threshold: 3);
 
        for (var i = 0; i < 3; i++)
        {
            Assert.Equal(503, await pipeline.ExecuteAsync(ct => new ValueTask<int>(503)));
        }
 
        Assert.Equal(CircuitState.Open, controller.State);
        await Assert.ThrowsAsync<CircuitBrokenException>(async () => await pipeline.ExecuteAsync(Ok));
    }
 
    [Fact]
    public async Task Isolate_rejects_every_call_until_reset()
    {
        var time = new FakeTimeProvider();
        var controller = new CircuitBreakerController();
        var pipeline = Pipeline(time, o => o.Controller = controller);
 
        controller.Isolate();
        time.Advance(TimeSpan.FromDays(1));
 
        var ex = await Assert.ThrowsAsync<CircuitBrokenException>(async () => await pipeline.ExecuteAsync(Ok));
        Assert.Equal(CircuitState.Isolated, ex.State);
        Assert.Null(ex.RetryAfter);
        Assert.Equal(CircuitState.Isolated, controller.State);
 
        controller.Reset();
        Assert.Equal(CircuitState.Closed, controller.State);
        Assert.Equal(1, await pipeline.ExecuteAsync(Ok));
    }
 
    [Fact]
    public async Task Reset_closes_an_open_circuit_and_clears_the_count()
    {
        var time = new FakeTimeProvider();
        var controller = new CircuitBreakerController();
        var pipeline = Pipeline(time, o => o.Controller = controller);
        await FailTimes(pipeline, 3);
 
        controller.Reset();
 
        Assert.Equal(CircuitState.Closed, controller.State);
        Assert.Equal(1, await pipeline.ExecuteAsync(Ok));
        await FailTimes(pipeline, 2);
        Assert.Equal(CircuitState.Closed, controller.State);
    }
 
    [Fact]
    public async Task A_call_that_finishes_after_the_circuit_was_isolated_and_reset_is_ignored()
    {
        var time = new FakeTimeProvider();
        var controller = new CircuitBreakerController();
        var pipeline = Pipeline(time, o => o.Controller = controller, threshold: 1);
        var release = new TaskCompletionSource();
        var started = new TaskCompletionSource();
 
        var running = pipeline.ExecuteAsync<int>(async ct => { started.SetResult(); await release.Task; throw new InvalidOperationException("late failure"); }).AsTask();
        await started.Task;
        controller.Isolate();
        controller.Reset();
        release.SetResult();
 
        await Assert.ThrowsAsync<InvalidOperationException>(() => running);     // the caller still sees its own failure
        Assert.Equal(CircuitState.Closed, controller.State);                    // but it did not open the fresh circuit (threshold is 1)
    }
 
    [Fact]
    public async Task Callbacks_report_each_transition_in_order()
    {
        var time = new FakeTimeProvider();
        var log = new List<string>();
        CircuitBreakerEventArgs opened = default;
        var pipeline = Pipeline(time, o =>
        {
            o.OnOpened = a => { log.Add($"opened {a.PreviousState}->{a.State}"); opened = a; };
            o.OnHalfOpened = a => log.Add($"half {a.PreviousState}->{a.State}");
            o.OnClosed = a => log.Add($"closed {a.PreviousState}->{a.State}");
        });
 
        await FailTimes(pipeline, 3);
        time.Advance(Break);
        await pipeline.ExecuteAsync(Ok);
 
        Assert.Equal(new[] { "opened Closed->Open", "half Open->HalfOpen", "closed HalfOpen->Closed" }, log);
        Assert.Equal(Break, opened.BreakDuration);
        Assert.IsType<InvalidOperationException>(opened.Outcome!.Value.Exception);
    }
 
    [Fact]
    public async Task A_throwing_OnHalfOpened_does_not_leave_the_trial_slot_taken()
    {
        var time = new FakeTimeProvider();
        var controller = new CircuitBreakerController();
        var throwOnce = true;
        var pipeline = Pipeline(time, o =>
        {
            o.Controller = controller;
            o.OnHalfOpened = _ =>
            {
                if (throwOnce)
                {
                    throwOnce = false;
                    throw new FormatException("callback bug");
                }
            };
        });
        await FailTimes(pipeline, 3);
        time.Advance(Break);
 
        await Assert.ThrowsAsync<FormatException>(async () => await pipeline.ExecuteAsync(Ok));       // the callback's exception reaches the caller
 
        Assert.Equal(1, await pipeline.ExecuteAsync(Ok));       // the next call is allowed to be the trial: the slot was freed
        Assert.Equal(CircuitState.Closed, controller.State);
    }
 
    [Fact]
    public void Isolate_and_Reset_notify_too()
    {
        var time = new FakeTimeProvider();
        var controller = new CircuitBreakerController();
        var log = new List<string>();
        Pipeline(time, o =>
        {
            o.Controller = controller;
            o.OnOpened = a => log.Add($"opened {a.State}");
            o.OnClosed = a => log.Add($"closed {a.State}");
        });
 
        controller.Isolate();
        controller.Isolate();           // already isolated: no second notification
        controller.Reset();
        controller.Reset();             // already closed: no notification
 
        Assert.Equal(new[] { "opened Isolated", "closed Closed" }, log);
    }
 
    [Fact]
    public async Task A_callback_may_call_the_controller_without_deadlocking()
    {
        var time = new FakeTimeProvider();
        var controller = new CircuitBreakerController();
        var pipeline = Pipeline(time, o => { o.Controller = controller; o.OnOpened = a => _ = controller.State; }, threshold: 1);
 
        await FailTimes(pipeline, 1);
 
        Assert.Equal(CircuitState.Open, controller.State);
    }
 
    [Fact]
    public void A_controller_cannot_be_shared_and_is_unusable_before_the_pipeline_is_built()
    {
        var controller = new CircuitBreakerController();
        Assert.Throws<InvalidOperationException>(() => controller.State);
        Assert.Throws<InvalidOperationException>(controller.Isolate);
 
        var options = new CircuitBreakerOptions { Controller = controller };
        new ResiliencePipelineBuilder().AddCircuitBreaker(options).Build();
 
        Assert.Throws<InvalidOperationException>(() => new ResiliencePipelineBuilder().AddCircuitBreaker(options).Build());
    }
 
    [Fact]
    public async Task Each_built_pipeline_has_its_own_state()
    {
        var time = new FakeTimeProvider();
        var builder = new ResiliencePipelineBuilder { TimeProvider = time }.AddCircuitBreaker(o => o.FailureThreshold = 1);
        var first = builder.Build();
        var second = builder.Build();
 
        await Assert.ThrowsAsync<InvalidOperationException>(async () => await first.ExecuteAsync(Fail));
 
        await Assert.ThrowsAsync<CircuitBrokenException>(async () => await first.ExecuteAsync(Ok));
        Assert.Equal(1, await second.ExecuteAsync(Ok));
    }
 
    [Fact]
    public async Task Fallback_outside_the_breaker_answers_while_the_circuit_is_open()
    {
        var time = new FakeTimeProvider();
        var calls = 0;
        var pipeline = new ResiliencePipelineBuilder { TimeProvider = time }
            .AddFallback<int>((outcome, _) => new ValueTask<int>(outcome.Exception is CircuitBrokenException ? -2 : -1))
            .AddCircuitBreaker(o => { o.FailureThreshold = 2; o.BreakDuration = Break; })
            .Build();
 
        Assert.Equal(-1, await pipeline.ExecuteAsync<int>(ct => { calls++; throw new InvalidOperationException(); }));
        Assert.Equal(-1, await pipeline.ExecuteAsync<int>(ct => { calls++; throw new InvalidOperationException(); }));
        Assert.Equal(-2, await pipeline.ExecuteAsync<int>(ct => { calls++; return Ok(ct); }));      // rejected by the open circuit
 
        Assert.Equal(2, calls);
    }
 
    [Fact]
    public async Task A_retry_outside_the_breaker_stops_trying_once_it_opens_when_it_does_not_handle_the_rejection()
    {
        var time = new FakeTimeProvider();
        var calls = 0;
        var pipeline = new ResiliencePipelineBuilder { TimeProvider = time }
            .AddRetry(o => { o.MaxRetryAttempts = 10; o.Delay = TimeSpan.Zero; o.Handle<InvalidOperationException>(); })
            .AddCircuitBreaker(o => { o.FailureThreshold = 3; o.BreakDuration = Break; })
            .Build();
 
        await Assert.ThrowsAsync<CircuitBrokenException>(async () =>
            await pipeline.ExecuteAsync<int>(ct => { calls++; throw new InvalidOperationException(); }));
 
        Assert.Equal(3, calls);     // 3 failures opened the circuit; the 4th attempt was rejected and ended the retries
    }
 
    [Fact]
    public void Sync_Execute_goes_through_the_breaker()
    {
        var time = new FakeTimeProvider();
        var pipeline = Pipeline(time, threshold: 1);
 
        Assert.Throws<InvalidOperationException>(() => pipeline.Execute<int>(ct => throw new InvalidOperationException()));
        Assert.Throws<CircuitBrokenException>(() => pipeline.Execute(ct => 1));
    }
 
    [Fact]
    public async Task An_exception_from_ShouldHandle_propagates_and_records_nothing()
    {
        var time = new FakeTimeProvider();
        var controller = new CircuitBreakerController();
        var pipeline = Pipeline(time, o => { o.Controller = controller; o.ShouldHandle = _ => throw new FormatException("predicate bug"); }, threshold: 1);
 
        await Assert.ThrowsAsync<FormatException>(async () => await pipeline.ExecuteAsync(Ok));
        await Assert.ThrowsAsync<FormatException>(async () => await pipeline.ExecuteAsync<int>(ct => throw new InvalidOperationException()));
 
        Assert.Equal(CircuitState.Closed, controller.State);
    }
 
    [Fact]
    public void Invalid_options_are_rejected_and_options_are_copied()
    {
        var builder = new ResiliencePipelineBuilder();
        Assert.Throws<ArgumentOutOfRangeException>(() => builder.AddCircuitBreaker(o => o.FailureThreshold = 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => builder.AddCircuitBreaker(o => o.BreakDuration = TimeSpan.Zero));
        Assert.Throws<ArgumentOutOfRangeException>(() => builder.AddCircuitBreaker(o => o.BreakDuration = TimeSpan.FromSeconds(-1)));
        Assert.Throws<ArgumentNullException>(() => builder.AddCircuitBreaker((CircuitBreakerOptions)null!));
        Assert.Throws<ArgumentNullException>(() => builder.AddCircuitBreaker((Action<CircuitBreakerOptions>)null!));
 
        var options = new CircuitBreakerOptions { FailureThreshold = 1 };
        var pipeline = new ResiliencePipelineBuilder().AddCircuitBreaker(options).Build();
        options.FailureThreshold = 100;
        Assert.Throws<InvalidOperationException>(() => pipeline.Execute<int>(ct => throw new InvalidOperationException()));
        Assert.Throws<CircuitBrokenException>(() => pipeline.Execute(ct => 1));
    }
}
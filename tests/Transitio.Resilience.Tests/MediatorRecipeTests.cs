using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Transitio.Mediator;
 
namespace Transitio.Resilience.Tests;
 
// This file compiles and runs the Mediator recipe from docs/resilience.md ("Mediator: a ResilienceBehavior").
// Keep the behavior below identical to the one in the docs. Transitio.Resilience does not reference Transitio.Mediator;
// only this test project does.
 
/// <summary>Opt-in marker: only requests that implement it run through a resilience pipeline.</summary>
public interface IResilientRequest
{
    /// <summary>The name of the pipeline registered with <c>AddPipeline</c>.</summary>
    string Pipeline => "default";
}
 
public sealed class ResilienceBehavior<TRequest, TResponse> : IPipelineBehavior<TRequest, TResponse>
    where TRequest : IRequest<TResponse>
{
    private readonly IServiceProvider _services;
 
    public ResilienceBehavior(IServiceProvider services) => _services = services;
 
    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
    {
        if (request is not IResilientRequest resilient)
        {
            return await next();
        }
 
        var pipeline = _services.GetRequiredService<ResiliencePipelineProvider>().GetPipeline(resilient.Pipeline);
 
        // RequestHandlerDelegate takes no token, so the pipeline's linked token cannot reach the handler. WaitAsync lets a
        // timeout (or cancellation) stop *waiting*; the handler itself keeps running with the original token.
        return await pipeline.ExecuteAsync(async token => await next().WaitAsync(token).ConfigureAwait(false), cancellationToken);
    }
}
 
// Request types and handlers used by the tests. Static counters are per test through the unique Key.
public sealed class FlakyQuery : IRequest<string>, IResilientRequest
{
    public string Key { get; init; } = Guid.NewGuid().ToString();
}
 
public sealed class FlakyQueryHandler : IRequestHandler<FlakyQuery, string>
{
    public static readonly System.Collections.Concurrent.ConcurrentDictionary<string, int> Calls = new();
 
    public Task<string> Handle(FlakyQuery request, CancellationToken cancellationToken)
    {
        var call = Calls.AddOrUpdate(request.Key, 1, (_, n) => n + 1);
        return call < 3 ? throw new InvalidOperationException("transient") : Task.FromResult($"ok after {call}");
    }
}
 
public sealed class PlainCommand : IRequest<string>
{
    public string Key { get; init; } = Guid.NewGuid().ToString();
}
 
public sealed class PlainCommandHandler : IRequestHandler<PlainCommand, string>
{
    public static readonly System.Collections.Concurrent.ConcurrentDictionary<string, int> Calls = new();
 
    public Task<string> Handle(PlainCommand request, CancellationToken cancellationToken)
    {
        Calls.AddOrUpdate(request.Key, 1, (_, n) => n + 1);
        throw new InvalidOperationException("not idempotent, must not be retried");
    }
}
 
public sealed class EchoQuery : IRequest<string>
{
}
 
public sealed class EchoQueryHandler : IRequestHandler<EchoQuery, string>
{
    public Task<string> Handle(EchoQuery request, CancellationToken cancellationToken) => Task.FromResult("echo");
}
 
public sealed class SlowQuery : IRequest<string>, IResilientRequest
{
    public string Pipeline => "with-timeout";
 
    public static TaskCompletionSource Release { get; set; } = new();
}
 
public sealed class SlowQueryHandler : IRequestHandler<SlowQuery, string>
{
    public async Task<string> Handle(SlowQuery request, CancellationToken cancellationToken)
    {
        await SlowQuery.Release.Task;
        return "late answer";
    }
}
 
public sealed class BreakerQuery : IRequest<int>, IResilientRequest
{
    public string Pipeline => "breaker";
}
 
public sealed class BreakerQueryHandler : IRequestHandler<BreakerQuery, int>
{
    public static int Calls;
 
    public Task<int> Handle(BreakerQuery request, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref Calls);
        throw new InvalidOperationException("downstream is down");
    }
}
 
public class MediatorRecipeTests
{
    private static ServiceProvider Build(FakeTimeProvider time)
    {
        var services = new ServiceCollection();
        services.AddSingleton<TimeProvider>(time);
        services.AddTransitioResilience()
            .AddPipeline("default", b => b.AddRetry(o => { o.MaxRetryAttempts = 3; o.Delay = TimeSpan.Zero; }))
            .AddPipeline("with-timeout", b => b.AddTimeout(TimeSpan.FromSeconds(5)))
            .AddPipeline("breaker", b => b.AddCircuitBreaker(o => { o.FailureThreshold = 2; o.BreakDuration = TimeSpan.FromMinutes(1); }));
        services.AddTransitioMediator(typeof(MediatorRecipeTests).Assembly);
        return services.BuildServiceProvider();
    }
 
    [Fact]
    public async Task An_opted_in_request_is_retried_through_the_mediator()
    {
        using var provider = Build(new FakeTimeProvider());
        var request = new FlakyQuery();
 
        var result = await provider.GetRequiredService<IMediator>().Send(request);
 
        Assert.Equal("ok after 3", result);
        Assert.Equal(3, FlakyQueryHandler.Calls[request.Key]);
    }
 
    [Fact]
    public async Task The_behavior_is_harmless_in_a_container_that_scans_it_but_registers_no_resilience()
    {
        var services = new ServiceCollection();
        services.AddTransitioMediator(typeof(MediatorRecipeTests).Assembly);      // discovers ResilienceBehavior<,> for every request
        using var provider = services.BuildServiceProvider();
 
        Assert.Equal("echo", await provider.GetRequiredService<IMediator>().Send(new EchoQuery()));
    }
 
    [Fact]
    public async Task A_request_without_the_marker_is_not_retried()
    {
        using var provider = Build(new FakeTimeProvider());
        var request = new PlainCommand();
 
        await Assert.ThrowsAsync<InvalidOperationException>(async () => await provider.GetRequiredService<IMediator>().Send(request));
 
        Assert.Equal(1, PlainCommandHandler.Calls[request.Key]);
    }
 
    [Fact]
    public async Task A_timeout_stops_waiting_for_a_slow_handler_but_the_handler_keeps_running()
    {
        var time = new FakeTimeProvider();
        using var provider = Build(time);
        SlowQuery.Release = new TaskCompletionSource();
 
        var pending = provider.GetRequiredService<IMediator>().Send(new SlowQuery());
        time.Advance(TimeSpan.FromSeconds(5));
 
        var ex = await Assert.ThrowsAsync<TimeoutRejectedException>(() => pending);
        Assert.Equal(TimeSpan.FromSeconds(5), ex.Timeout);
        SlowQuery.Release.SetResult();      // the abandoned handler can still finish; its result is discarded
    }
 
    [Fact]
    public async Task The_circuit_breaker_state_is_shared_by_all_sends_and_protects_the_handler()
    {
        using var provider = Build(new FakeTimeProvider());
        var mediator = provider.GetRequiredService<IMediator>();
        BreakerQueryHandler.Calls = 0;
 
        await Assert.ThrowsAsync<InvalidOperationException>(async () => await mediator.Send(new BreakerQuery()));
        await Assert.ThrowsAsync<InvalidOperationException>(async () => await mediator.Send(new BreakerQuery()));
        await Assert.ThrowsAsync<CircuitBrokenException>(async () => await mediator.Send(new BreakerQuery()));
 
        Assert.Equal(2, BreakerQueryHandler.Calls);     // the third send never reached the handler
    }
 
    [Fact]
    public async Task Caller_cancellation_flows_through_the_behavior()
    {
        using var provider = Build(new FakeTimeProvider());
        SlowQuery.Release = new TaskCompletionSource();
        using var cts = new CancellationTokenSource();
 
        var pending = provider.GetRequiredService<IMediator>().Send(new SlowQuery(), cts.Token);
        cts.Cancel();
 
        var ex = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
        Assert.IsNotType<TimeoutRejectedException>(ex);
        SlowQuery.Release.SetResult();
    }
}
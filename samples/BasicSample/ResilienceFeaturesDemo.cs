using Microsoft.Extensions.DependencyInjection;
using Transitio.Mediator;
using Transitio.Resilience;
 
namespace BasicSample.ResilienceFeatures;
 
// ============================================================================
// Transitio.Resilience demo: a flaky operation protected by retry, timeout, fallback and circuit breaker
// strategies, plus named pipelines and the Mediator recipe.
// The demo uses tiny delays so it finishes quickly; real code would use seconds.
// ============================================================================
 
public static class ResilienceFeaturesDemo
{
    public static async Task RunAsync()
    {
        Console.WriteLine("=== Transitio.Resilience ===");
 
        await RunRetryUntilSuccessDemo();
        await RunExhaustedRetriesDemo();
        await RunResultBasedRetryDemo();
        await RunCancellationDemo();
        await RunTimeoutDemo();
        await RunFallbackDemo();
        await RunCircuitBreakerDemo();
        await RunMediatorRecipeDemo();
        await RunNamedPipelineDemo();
    }
 
    // A call that fails twice and then succeeds: the pipeline retries with exponential backoff and jitter.
    private static async Task RunRetryUntilSuccessDemo()
    {
        var pipeline = new ResiliencePipelineBuilder()
            .AddRetry(o =>
            {
                o.MaxRetryAttempts = 3;
                o.Delay = TimeSpan.FromMilliseconds(20);
                o.BackoffType = BackoffType.Exponential;
                o.UseJitter = true;
                o.OnRetry = a => Console.WriteLine($"- retry {a.RetryNumber} in {a.Delay.TotalMilliseconds:F0} ms after: {a.Outcome.Exception!.Message}");
            })
            .Build();
 
        var attempts = 0;
        var body = await pipeline.ExecuteAsync(ct =>
        {
            attempts++;
            return attempts < 3
                ? throw new HttpRequestException($"503 on attempt {attempts}")
                : new ValueTask<string>($"payload after {attempts} attempts");
        });
 
        Console.WriteLine($"- result: {body}");
    }
 
    // When the retries run out, the last exception comes out unchanged.
    private static async Task RunExhaustedRetriesDemo()
    {
        var pipeline = new ResiliencePipelineBuilder()
            .AddRetry(o => { o.MaxRetryAttempts = 2; o.Delay = TimeSpan.FromMilliseconds(5); })
            .Build();
 
        try
        {
            await pipeline.ExecuteAsync<int>(ct => throw new TimeoutException("service never answered"));
        }
        catch (TimeoutException ex)
        {
            Console.WriteLine($"- gave up after 3 calls: {ex.Message}");
        }
    }
 
    // A "successful" call can still be worth retrying: here a status code. Handle<Exception>() keeps retrying exceptions too.
    private static async Task RunResultBasedRetryDemo()
    {
        var pipeline = new ResiliencePipelineBuilder()
            .AddRetry(o =>
            {
                o.Delay = TimeSpan.FromMilliseconds(5);
                o.HandleResult<int>(status => status >= 500).Handle<HttpRequestException>();
            })
            .Build();
 
        var statuses = new Queue<int>(new[] { 503, 502, 200 });
        var final = await pipeline.ExecuteAsync(ct => new ValueTask<int>(statuses.Dequeue()));
 
        Console.WriteLine($"- final status: {final}");
    }
 
    // The caller's cancellation token stops the pipeline, even while it waits between retries.
    private static async Task RunCancellationDemo()
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(30));
        var pipeline = new ResiliencePipelineBuilder()
            .AddRetry(o => { o.MaxRetryAttempts = 10; o.Delay = TimeSpan.FromSeconds(10); })
            .Build();
 
        try
        {
            await pipeline.ExecuteAsync<int>(ct => throw new InvalidOperationException("still failing"), cts.Token);
        }
        catch (OperationCanceledException)
        {
            Console.WriteLine("- cancelled while waiting for the next retry (no 10 second wait)");
        }
    }
 
    // A timeout inside a retry limits each attempt: the slow first attempt is cancelled and the retry succeeds.
    private static async Task RunTimeoutDemo()
    {
        var pipeline = new ResiliencePipelineBuilder()
            .AddRetry(o => { o.MaxRetryAttempts = 2; o.Delay = TimeSpan.FromMilliseconds(5); })
            .AddTimeout(new TimeoutOptions
            {
                Timeout = TimeSpan.FromMilliseconds(100),
                OnTimeout = a => Console.WriteLine($"- attempt timed out after {a.Timeout.TotalMilliseconds:F0} ms"),
            })
            .Build();
 
        var attempts = 0;
        var answer = await pipeline.ExecuteAsync(async ct =>
        {
            attempts++;
            await Task.Delay(attempts == 1 ? TimeSpan.FromSeconds(30) : TimeSpan.FromMilliseconds(1), ct);   // the 1st attempt is far too slow
            return "answer";
        });
 
        Console.WriteLine($"- {answer} on attempt {attempts}");
    }
 
    // The fallback is added first so it wraps the others: it only runs after the retries have given up.
    private static async Task RunFallbackDemo()
    {
        var pipeline = new ResiliencePipelineBuilder()
            .AddFallback<string>(
                (outcome, ct) => new ValueTask<string>($"last known price (live lookup failed: {outcome.Exception!.Message})"))
            .AddRetry(o => { o.MaxRetryAttempts = 2; o.Delay = TimeSpan.FromMilliseconds(5); })
            .Build();
 
        var calls = 0;
        var price = await pipeline.ExecuteAsync<string>(ct => { calls++; throw new HttpRequestException("pricing service down"); });
 
        Console.WriteLine($"- {price} after {calls} calls");
    }
 
    // After three failures in a row the circuit opens and calls are rejected without touching the failing service;
    // after the break one trial call is allowed, and its success closes the circuit again.
    private static async Task RunCircuitBreakerDemo()
    {
        var controller = new CircuitBreakerController();
        var pipeline = new ResiliencePipelineBuilder()
            .AddCircuitBreaker(o =>
            {
                o.FailureThreshold = 3;
                o.BreakDuration = TimeSpan.FromMilliseconds(150);
                o.Controller = controller;
                o.OnOpened = a => Console.WriteLine($"- circuit opened for {a.BreakDuration?.TotalMilliseconds:F0} ms");
                o.OnClosed = a => Console.WriteLine("- circuit closed again");
            })
            .Build();
 
        var serviceCalls = 0;
        for (var i = 1; i <= 5; i++)
        {
            try
            {
                await pipeline.ExecuteAsync<int>(ct => { serviceCalls++; throw new HttpRequestException("service down"); });
            }
            catch (CircuitBrokenException ex)
            {
                Console.WriteLine($"- call {i}: rejected, circuit is {ex.State}");
            }
            catch (HttpRequestException)
            {
                Console.WriteLine($"- call {i}: the service failed");
            }
        }
 
        await Task.Delay(200);      // longer than the break
        var answer = await pipeline.ExecuteAsync(ct => { serviceCalls++; return new ValueTask<int>(42); });
 
        Console.WriteLine($"- trial call succeeded ({answer}); state {controller.State}; the service saw {serviceCalls} of 6 calls");
    }
 
    // The Mediator recipe from docs/resilience.md: requests that opt in run through a named resilience pipeline.
    private static async Task RunMediatorRecipeDemo()
    {
        var services = new ServiceCollection();
        services.AddTransitioResilience()
            .AddPipeline("default", b => b.AddRetry(o => { o.MaxRetryAttempts = 3; o.Delay = TimeSpan.FromMilliseconds(5); }));
        services.AddTransitioMediator();      // no scan: this demo registers its handler and the behavior by hand
        services.AddTransient<IRequestHandler<FetchGreeting, string>, FetchGreetingHandler>();
        services.AddTransient(typeof(IPipelineBehavior<,>), typeof(ResilienceBehavior<,>));
        await using var provider = services.BuildServiceProvider();
 
        var greeting = await provider.GetRequiredService<IMediator>().Send(new FetchGreeting());
 
        Console.WriteLine($"- mediator request: {greeting} (the handler failed twice first)");
    }
 
    // Named pipelines from DI: register once, inject ResiliencePipelineProvider, reuse everywhere.
    private static async Task RunNamedPipelineDemo()
    {
        var services = new ServiceCollection();
        services.AddTransitioResilience()
            .AddPipeline("inventory", b => b.AddRetry(o => { o.MaxRetryAttempts = 2; o.Delay = TimeSpan.FromMilliseconds(5); }));
        await using var provider = services.BuildServiceProvider();
 
        var pipeline = provider.GetRequiredService<ResiliencePipelineProvider>().GetPipeline("inventory");
        var calls = 0;
        var stock = await pipeline.ExecuteAsync(ct => ++calls < 2 ? throw new IOException("inventory service busy") : new ValueTask<int>(120));
 
        Console.WriteLine($"- 'inventory' pipeline: stock {stock} after {calls} calls");
    }
}
 
// ---- Mediator recipe types (see docs/resilience.md) ----
 
public interface IResilientRequest
{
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
        return await pipeline.ExecuteAsync(async token => await next().WaitAsync(token).ConfigureAwait(false), cancellationToken);
    }
}
 
public sealed class FetchGreeting : IRequest<string>, IResilientRequest
{
}
 
public sealed class FetchGreetingHandler : IRequestHandler<FetchGreeting, string>
{
    private static int _calls;
 
    public Task<string> Handle(FetchGreeting request, CancellationToken cancellationToken)
        => ++_calls < 3 ? throw new IOException("greeting service busy") : Task.FromResult("Hello from a flaky service");
}
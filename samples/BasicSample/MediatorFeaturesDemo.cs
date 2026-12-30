using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Transitio.Mediator;
 
namespace BasicSample.MediatorFeatures;
 
// ============================================================================
// Requests, notifications, handlers, and a pipeline behavior used by the
// Transitio.Mediator feature demo.
// ============================================================================
 
// A request that returns a value.
public sealed class Greet : IRequest<string>
{
    public Greet(string name) => Name = name;
    public string Name { get; }
}
 
public sealed class GreetHandler : IRequestHandler<Greet, string>
{
    public Task<string> Handle(Greet request, CancellationToken cancellationToken)
        => Task.FromResult($"Hello, {request.Name}!");
}
 
// A void request (no response) - demonstrates IRequest/IRequestHandler<TRequest> (Unit) instead
// of the value-returning IRequest<TResponse>/IRequestHandler<TRequest,TResponse> above.
public sealed class DoWork : IRequest
{
    public DoWork(string tag) => Tag = tag;
    public string Tag { get; }
}
 
public sealed class DoWorkHandler : IRequestHandler<DoWork>
{
    public Task Handle(DoWork request, CancellationToken cancellationToken)
    {
        Console.WriteLine($"  [work] completed '{request.Tag}'");
        return Task.CompletedTask;
    }
}
 
// A CLOSED pipeline behavior - fixed to Greet/string, unlike the open-generic LoggingBehavior<,>
// below. Discovered by the same assembly scan via the closed-interface path, not the open-generic
// path.
public sealed class GreetAuditBehavior : IPipelineBehavior<Greet, string>
{
    public async Task<string> Handle(Greet request, RequestHandlerDelegate<string> next, CancellationToken cancellationToken)
    {
        Console.WriteLine($"  [audit] auditing Greet for {request.Name}");
        return await next();
    }
}
 
// A notification with two handlers; both fire on publish.
public sealed class UserRegistered : INotification
{
    public UserRegistered(string email) => Email = email;
    public string Email { get; }
}
 
public sealed class SendWelcomeEmail : INotificationHandler<UserRegistered>
{
    public Task Handle(UserRegistered notification, CancellationToken cancellationToken)
    {
        Console.WriteLine($"  [email]  welcome sent to {notification.Email}");
        return Task.CompletedTask;
    }
}
 
public sealed class WriteAuditLog : INotificationHandler<UserRegistered>
{
    public Task Handle(UserRegistered notification, CancellationToken cancellationToken)
    {
        Console.WriteLine($"  [audit]  registered {notification.Email}");
        return Task.CompletedTask;
    }
}
 
// An open-generic pipeline behavior that wraps every request. AddTransitioMediator's assembly
// scan discovers it automatically and registers it against the open IPipelineBehavior<,> service
// type, so no manual registration is needed.
public sealed class LoggingBehavior<TRequest, TResponse> : IPipelineBehavior<TRequest, TResponse>
    where TRequest : IRequest<TResponse>
{
    public async Task<TResponse> Handle(
        TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
    {
        Console.WriteLine($"  [pipeline] before {typeof(TRequest).Name}");
        var response = await next();
        Console.WriteLine($"  [pipeline] after  {typeof(TRequest).Name}");
        return response;
    }
}
 
// A notification with a handler that throws (declared first) and one that succeeds (declared
// second) - both run even though the first one fails, and the failure surfaces afterward as an
// AggregateException.
public sealed class FlakyNotification : INotification
{
    public FlakyNotification(string tag) => Tag = tag;
    public string Tag { get; }
}
 
public sealed class ThrowingHandler : INotificationHandler<FlakyNotification>
{
    public Task Handle(FlakyNotification notification, CancellationToken cancellationToken)
        => throw new InvalidOperationException($"boom handling '{notification.Tag}'");
}
 
public sealed class SucceedingHandler : INotificationHandler<FlakyNotification>
{
    public Task Handle(FlakyNotification notification, CancellationToken cancellationToken)
    {
        Console.WriteLine($"  [flaky] succeeding handler still ran for '{notification.Tag}'");
        return Task.CompletedTask;
    }
}
 
// Two handlers that each take ~300 ms: Sequential publishing takes ~600 ms, Parallel ~300 ms.
public sealed class SlowNotification : INotification
{
}
 
public sealed class SlowHandlerOne : INotificationHandler<SlowNotification>
{
    public Task Handle(SlowNotification notification, CancellationToken cancellationToken) => Task.Delay(300, cancellationToken);
}
 
public sealed class SlowHandlerTwo : INotificationHandler<SlowNotification>
{
    public Task Handle(SlowNotification notification, CancellationToken cancellationToken) => Task.Delay(300, cancellationToken);
}
 
// A notification with zero registered handlers - Publish should be a no-op, not an error.
public sealed class UnhandledNotification : INotification
{
}
 
// A behavior fixed to a specific response type (string) - generic only in TRequest. Only
// behaviors generic in BOTH type parameters are auto-discovered by AddTransitioMediator's
// assembly scan, so this one is registered explicitly instead: per request type (RunAsync step 8)
// or via AddTransitioPipelineBehavior (step 9), because the container can't register it as an open generic.
public sealed class StringResponseAuditBehavior<TRequest> : IPipelineBehavior<TRequest, string>
    where TRequest : IRequest<string>
{
    public async Task<string> Handle(
        TRequest request, RequestHandlerDelegate<string> next, CancellationToken cancellationToken)
    {
        Console.WriteLine($"  [manual-partial-generic] wrapping {typeof(TRequest).Name}");
        return await next();
    }
}
 
public static class MediatorFeaturesDemo
{
    public static async Task RunAsync()
    {
        Console.WriteLine("=== Transitio.Mediator features ===");
 
        // Scanning this assembly discovers handlers and every open-generic IPipelineBehavior<,> in
        // it, including LoggingFeatures.CorrelationLoggingBehavior<,> (which needs ILogger<>) - so
        // AddLogging() is required here even though this demo doesn't log anything itself.
        var provider = new ServiceCollection()
            .AddLogging()
            .AddTransitioMediator(typeof(MediatorFeaturesDemo).Assembly)
            .BuildServiceProvider();
 
        var mediator = provider.GetRequiredService<IMediator>();
 
        // 1. Send a request through the pipeline to its single handler. GreetAuditBehavior
        //    (closed) and LoggingBehavior<,> (open-generic) both wrap it.
        var greeting = await mediator.Send(new Greet("Ada"));
        Console.WriteLine($"Send(Greet) -> {greeting}");
 
        // 2. Publish a notification to every registered handler.
        Console.WriteLine("Publish(UserRegistered) ->");
        await mediator.Publish(new UserRegistered("ada@example.com"));
 
        // 3. A void request (IRequest / IRequestHandler<TRequest>) - no response value.
        await mediator.Send(new DoWork("nightly-cleanup"));
 
        // 4. AddTransitioMediator with an explicit ServiceLifetime, overriding the default
        //    Transient, in its own container.
        var singletonProvider = new ServiceCollection()
            .AddLogging()
            .AddTransitioMediator(ServiceLifetime.Singleton, typeof(MediatorFeaturesDemo).Assembly)
            .BuildServiceProvider();
 
        var singletonMediator = singletonProvider.GetRequiredService<IMediator>();
        Console.WriteLine($"Send(Greet) with Singleton lifetime -> {await singletonMediator.Send(new Greet("Grace"))}");
 
        // 5. A notification with a handler that throws: the other handler for the same
        //    notification still runs, and the failure surfaces afterward as an AggregateException
        //    - one faulty handler never silently swallows the rest.
        try
        {
            await mediator.Publish(new FlakyNotification("batch-1"));
            Console.WriteLine("- (unexpected) FlakyNotification completed without throwing");
        }
        catch (AggregateException ex)
        {
            Console.WriteLine($"- Publish surfaced {ex.InnerExceptions.Count} failure(s) as AggregateException: {ex.InnerExceptions[0].Message}");
        }
 
        // 6. Publishing a notification with zero registered handlers is a no-op.
        await mediator.Publish(new UnhandledNotification());
        Console.WriteLine("Publish(UnhandledNotification) with no handlers -> completed as a no-op");
 
        // 7. Response widening: IRequest<out TResponse> is covariant, so Send<object>(...) compiles,
        //    but no handler is registered against IRequestHandler<Greet, object> (only
        //    IRequestHandler<Greet, string> is) - it throws a clear "no handler" error instead of
        //    silently succeeding, even on a mediator that has already handled Greet/string (the
        //    wrapper cache is keyed by request type and response type).
        var widenedServices = new ServiceCollection().AddLogging();
        widenedServices.AddTransitioMediator(typeof(MediatorFeaturesDemo).Assembly);
        var widenedMediator = widenedServices.BuildServiceProvider().GetRequiredService<IMediator>();
        await widenedMediator.Send(new Greet("warm-up"));   // caches the Greet/string wrapper first
        try
        {
            await widenedMediator.Send<object>(new Greet("Widened"));
            Console.WriteLine("- (unexpected) widened Send succeeded");
        }
        catch (InvalidOperationException ex)
        {
            Console.WriteLine($"- Send<object>(Greet) found no handler: {ex.Message}");
        }
 
        // 8. A partially-generic behavior (fixed to TResponse=string) isn't auto-discovered by the
        //    assembly scan - only behaviors generic in both type parameters are. Unlike a
        //    fully-open behavior (both type params free, same arity as IPipelineBehavior<,>), the
        //    stock DI container refuses services.AddTransient(typeof(IPipelineBehavior<,>),
        //    typeof(StringResponseAuditBehavior<>)) outright - "Arity of open generic service type
        //    ... does not equal arity of open generic implementation type" - since the service has
        //    2 open parameters and the behavior only has 1 (TResponse is fixed to string). Manual
        //    registration for a partially-generic behavior has to close it per request type instead.
        var manualServices = new ServiceCollection().AddLogging();
        manualServices.AddTransitioMediator(typeof(MediatorFeaturesDemo).Assembly);
        manualServices.AddTransient<IPipelineBehavior<Greet, string>, StringResponseAuditBehavior<Greet>>();
        var manualProvider = manualServices.BuildServiceProvider();
        var manualMediator = manualProvider.GetRequiredService<IMediator>();
        Console.WriteLine($"Send(Greet) with manually-registered partial-generic behavior -> {await manualMediator.Send(new Greet("Manual"))}");
 
        // 9. The same partially-generic behavior via AddTransitioPipelineBehavior: it closes the behavior
        //    over every concrete string-returning request type in the given assemblies (and skips any
        //    that violate its constraints), so there is no per-request AddTransient to write.
        var helperServices = new ServiceCollection().AddLogging();
        helperServices.AddTransitioMediator(typeof(MediatorFeaturesDemo).Assembly);
        helperServices.AddTransitioPipelineBehavior(typeof(StringResponseAuditBehavior<>), typeof(MediatorFeaturesDemo).Assembly);
        var helperMediator = helperServices.BuildServiceProvider().GetRequiredService<IMediator>();
        Console.WriteLine($"Send(Greet) with AddTransitioPipelineBehavior -> {await helperMediator.Send(new Greet("Helper"))}");
 
        // 10. Parallel notification publishing: every handler is started before any is awaited, so
        //     handlers overlap wherever they await. Sequential (the default) runs them one at a time.
        //     Failures from every handler are still collected into one AggregateException.
        foreach (var strategy in new[] { NotificationPublishStrategy.Sequential, NotificationPublishStrategy.Parallel })
        {
            var publishServices = new ServiceCollection().AddLogging();
            publishServices.AddTransitioMediator(o => o.PublishStrategy = strategy);
            publishServices.AddTransient<INotificationHandler<SlowNotification>, SlowHandlerOne>();
            publishServices.AddTransient<INotificationHandler<SlowNotification>, SlowHandlerTwo>();
            var publishMediator = publishServices.BuildServiceProvider().GetRequiredService<IMediator>();
 
            var clock = System.Diagnostics.Stopwatch.StartNew();
            await publishMediator.Publish(new SlowNotification());
            Console.WriteLine($"Publish with two 300 ms handlers, {strategy} -> {(clock.ElapsedMilliseconds >= 550 ? "one after the other (~600 ms)" : "overlapped (~300 ms)")}");
        }
 
        // 11. Streaming requests: a handler yields items as it produces them (IAsyncEnumerable) and the caller
        //     consumes them with await foreach. Creating the stream runs nothing; the handler (and any
        //     IStreamPipelineBehavior wrapped around it) starts when enumeration starts. Here a closed behavior
        //     (found by the scan) drops odd squares, and breaking out early stops the handler.
        var streamServices = new ServiceCollection().AddLogging();
        streamServices.AddTransitioMediator(typeof(MediatorFeaturesDemo).Assembly);
        var streamMediator = streamServices.BuildServiceProvider().GetRequiredService<IMediator>();
 
        var stream = streamMediator.CreateStream(new Squares(6));   // nothing has run yet
        var squares = new List<int>();
        await foreach (var square in stream)
            squares.Add(square);
        Console.WriteLine($"CreateStream(Squares(6)) with an even-only stream behavior -> [{string.Join(", ", squares)}]");
 
        await foreach (var square in streamMediator.CreateStream(new Squares(1_000_000)))
        {
            if (square > 50) break;   // disposing the enumerator stops the handler; the other 999,990 are never produced
        }
        Console.WriteLine("Breaking out of an endless-looking stream early stopped the handler.");
 
        try
        {
            streamMediator.CreateStream(new UnhandledStream());
        }
        catch (InvalidOperationException ex)
        {
            Console.WriteLine($"CreateStream without a handler -> {ex.Message}");
        }
 
        // 12. Pre/post-processors: read-only hooks right around the handler, inside every behavior.
        //     Found by the same assembly scan as handlers and behaviors.
        var processorTrace = new List<string>();
        var processorServices = new ServiceCollection().AddLogging();
        processorServices.AddSingleton(processorTrace);
        processorServices.AddTransitioMediator(typeof(Salute).Assembly);
        var processorMediator = processorServices.BuildServiceProvider().GetRequiredService<IMediator>();
        var processed = await processorMediator.Send(new Salute("Processors"));
        Console.WriteLine($"Send(Salute) with pre/post-processors -> {processed}; order: {string.Join(" > ", processorTrace)}");
    }
}
 
// A stream request: the handler produces many items instead of one response.
public sealed record Squares(int Count) : IStreamRequest<int>;
 
public sealed class SquaresHandler : IStreamRequestHandler<Squares, int>
{
    public async IAsyncEnumerable<int> Handle(
        Squares request, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        for (var i = 1; i <= request.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await Task.Yield();   // stands in for a page fetch
            yield return i * i;
        }
    }
}
 
// A stream behavior wraps the sequence: this one keeps only the even squares.
public sealed class EvenOnlyStreamBehavior : IStreamPipelineBehavior<Squares, int>
{
    public IAsyncEnumerable<int> Handle(Squares request, StreamHandlerDelegate<int> next, CancellationToken cancellationToken)
        => Filter(next());
 
    private static async IAsyncEnumerable<int> Filter(IAsyncEnumerable<int> source)
    {
        await foreach (var value in source)
            if (value % 2 == 0)
                yield return value;
    }
}
 
public sealed record UnhandledStream : IStreamRequest<string>;
 
public sealed record Salute(string Name) : IRequest<string>;
 
public sealed class SaluteHandler : IRequestHandler<Salute, string>
{
    private readonly List<string> _trace;
    public SaluteHandler(List<string> trace) => _trace = trace;
 
    public Task<string> Handle(Salute request, CancellationToken cancellationToken)
    {
        _trace.Add("handler");
        return Task.FromResult($"Salut, {request.Name}!");
    }
}
 
public sealed class SaluteAuditPre : IRequestPreProcessor<Salute>
{
    private readonly List<string> _trace;
    public SaluteAuditPre(List<string> trace) => _trace = trace;
 
    public Task Process(Salute request, CancellationToken cancellationToken)
    {
        _trace.Add($"pre({request.Name})");
        return Task.CompletedTask;
    }
}
 
public sealed class SaluteAuditPost : IRequestPostProcessor<Salute, string>
{
    private readonly List<string> _trace;
    public SaluteAuditPost(List<string> trace) => _trace = trace;
 
    public Task Process(Salute request, string response, CancellationToken cancellationToken)
    {
        _trace.Add($"post({response})");
        return Task.CompletedTask;
    }
}
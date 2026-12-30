using System.Runtime.CompilerServices;
using Microsoft.Extensions.DependencyInjection;
using Transitio.Mediator;
using Xunit;
 
namespace Transitio.Mediator.Tests;
 
public sealed record CountTo(int Max) : IStreamRequest<int>;
public sealed record Silent() : IStreamRequest<string>;
public sealed record NoHandlerStream() : IStreamRequest<int>;
public sealed record WidenedStream() : IStreamRequest<string>;
public sealed record ScannedStream(int N) : IStreamRequest<int>;
public sealed record DoubleStream() : IStreamRequest<int>, IStreamRequest<string>;
 
public sealed class StreamLog
{
    public List<string> Entries { get; } = new();
    public void Add(string s) { lock (Entries) Entries.Add(s); }
}
 
public sealed class CountToHandler : IStreamRequestHandler<CountTo, int>
{
    private readonly StreamLog _log;
    public CountToHandler(StreamLog log) => _log = log;
 
    public async IAsyncEnumerable<int> Handle(CountTo request, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        _log.Add("handler:start");
        try
        {
            for (var i = 1; i <= request.Max; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                await Task.Yield();
                yield return i;
            }
        }
        finally
        {
            _log.Add("handler:finally");
        }
    }
}
 
public sealed class SilentHandler : IStreamRequestHandler<Silent, string>
{
    public async IAsyncEnumerable<string> Handle(Silent request, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await Task.CompletedTask;
        yield break;
    }
}
 
public sealed class ScannedStreamHandler : IStreamRequestHandler<ScannedStream, int>
{
    public async IAsyncEnumerable<int> Handle(ScannedStream request, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        for (var i = 0; i < request.N; i++) { await Task.Yield(); yield return i; }
    }
}
 
public sealed class NamedStreamBehavior : IStreamPipelineBehavior<CountTo, int>
{
    private readonly string _name; private readonly StreamLog _log; private readonly Func<IAsyncEnumerable<int>, IAsyncEnumerable<int>>? _shape;
    public NamedStreamBehavior(string name, StreamLog log, Func<IAsyncEnumerable<int>, IAsyncEnumerable<int>>? shape = null) { _name = name; _log = log; _shape = shape; }
 
    public IAsyncEnumerable<int> Handle(CountTo request, StreamHandlerDelegate<int> next, CancellationToken cancellationToken)
    {
        _log.Add($"{_name}:enter");
        var inner = next();
        return _shape == null ? Wrap(inner) : _shape(Wrap(inner));
    }
 
    private async IAsyncEnumerable<int> Wrap(IAsyncEnumerable<int> source)
    {
        await foreach (var item in source) { _log.Add($"{_name}:item{item}"); yield return item; }
    }
}
 
public sealed class NullStreamBehavior : IStreamPipelineBehavior<Silent, string>
{
    public IAsyncEnumerable<string> Handle(Silent request, StreamHandlerDelegate<string> next, CancellationToken cancellationToken) => null!;
}
 
public sealed class OpenStreamBehavior<TRequest, TResponse> : IStreamPipelineBehavior<TRequest, TResponse>
    where TRequest : IStreamRequest<TResponse>
{
    public static int Hits;
    public IAsyncEnumerable<TResponse> Handle(TRequest request, StreamHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
    {
        if (request is ScannedStream) Interlocked.Increment(ref Hits);
        return next();
    }
}
 
public class StreamingTests
{
    private static async Task<List<T>> ToListAsync<T>(IAsyncEnumerable<T> source, CancellationToken ct = default)
    {
        var list = new List<T>();
        await foreach (var item in source.WithCancellation(ct)) list.Add(item);
        return list;
    }
 
    private static (IMediator Mediator, StreamLog Log, ServiceProvider Provider) Build(Action<IServiceCollection>? extra = null)
    {
        var log = new StreamLog();
        var services = new ServiceCollection();
        services.AddSingleton(log);
        services.AddTransitioMediator();   // no scan: handlers are registered explicitly below
        services.AddTransient<IStreamRequestHandler<CountTo, int>, CountToHandler>();
        services.AddTransient<IStreamRequestHandler<Silent, string>, SilentHandler>();
        extra?.Invoke(services);
        var provider = services.BuildServiceProvider();
        return (provider.GetRequiredService<IMediator>(), log, provider);
    }
 
    // ---- basics
 
    [Fact]
    public async Task StreamsTheHandlersItems_InOrder()
    {
        var (mediator, _, _) = Build();
        Assert.Equal(new[] { 1, 2, 3 }, await ToListAsync(mediator.CreateStream(new CountTo(3))));
    }
 
    [Fact]
    public async Task EmptyStream_IsEmpty()
    {
        var (mediator, _, _) = Build();
        Assert.Empty(await ToListAsync(mediator.CreateStream(new Silent())));
    }
 
    [Fact]
    public async Task ObjectOverload_StreamsBoxedItems()
    {
        var (mediator, _, _) = Build();
        object request = new CountTo(2);
 
        Assert.Equal(new object?[] { 1, 2 }, await ToListAsync(mediator.CreateStream(request)));
    }
 
    // ---- eager checks, lazy execution
 
    [Fact]
    public void NullRequest_Throws()
    {
        var (mediator, _, _) = Build();
        Assert.Throws<ArgumentNullException>(() => mediator.CreateStream((IStreamRequest<int>)null!));
        Assert.Throws<ArgumentNullException>(() => mediator.CreateStream((object)null!));
    }
 
    [Fact]
    public void MissingHandler_ThrowsAtTheCall_NamingTheHandlerInterface()
    {
        var (mediator, _, _) = Build();
 
        var ex = Assert.Throws<InvalidOperationException>(() => mediator.CreateStream(new NoHandlerStream()));
 
        Assert.Contains("IStreamRequestHandler<NoHandlerStream, Int32>", ex.Message);
        Assert.Throws<InvalidOperationException>(() => mediator.CreateStream((object)new NoHandlerStream()));
    }
 
    [Fact]
    public void NonStreamObject_AndAmbiguousObject_AreRejected()
    {
        var (mediator, _, _) = Build();
 
        Assert.Throws<ArgumentException>(() => mediator.CreateStream((object)"not a request"));
        var ex = Assert.Throws<ArgumentException>(() => mediator.CreateStream((object)new DoubleStream()));
        Assert.Contains("several response types", ex.Message);
    }
 
    [Fact]
    public async Task NothingRuns_UntilEnumerated_AndEachEnumerationRunsAgain()
    {
        var (mediator, log, _) = Build();
 
        var stream = mediator.CreateStream(new CountTo(2));
        Assert.Empty(log.Entries);
 
        await ToListAsync(stream);
        Assert.Equal(new[] { "handler:start", "handler:finally" }, log.Entries);
 
        Assert.Equal(new[] { 1, 2 }, await ToListAsync(stream));
        Assert.Equal(4, log.Entries.Count);
    }
 
    // ---- cancellation, exceptions, disposal
 
    [Fact]
    public async Task TheCreateStreamToken_ReachesTheHandler()
    {
        var (mediator, _, _) = Build();
        using var cts = new CancellationTokenSource();
        var seen = new List<int>();
 
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (var i in mediator.CreateStream(new CountTo(100), cts.Token))
            {
                seen.Add(i);
                if (i == 3) cts.Cancel();
            }
        });
 
        Assert.Equal(new[] { 1, 2, 3 }, seen);
    }
 
    [Fact]
    public async Task ObjectOverload_PassesBothTokensToTheHandler()
    {
        var (mediator, _, _) = Build();
        using var viaCreate = new CancellationTokenSource();
        using var viaEnumerator = new CancellationTokenSource();
 
        viaCreate.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (var _ in mediator.CreateStream((object)new CountTo(5), viaCreate.Token)) { }
        });
 
        viaEnumerator.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (var _ in mediator.CreateStream((object)new CountTo(5)).WithCancellation(viaEnumerator.Token)) { }
        });
    }
 
    [Fact]
    public async Task WithCancellation_Token_ReachesTheHandler()
    {
        var (mediator, _, _) = Build();
        using var cts = new CancellationTokenSource();
        cts.Cancel();
 
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (var _ in mediator.CreateStream(new CountTo(5)).WithCancellation(cts.Token)) { }
        });
    }
 
    [Fact]
    public async Task BehaviorCode_AlsoWaitsForEnumeration_AndRunsOncePerEnumeration()
    {
        var (mediator, log, _) = Build(s =>
            s.AddTransient<IStreamPipelineBehavior<CountTo, int>>(sp => new NamedStreamBehavior("b", sp.GetRequiredService<StreamLog>())));
 
        var stream = mediator.CreateStream(new CountTo(1));
        Assert.Empty(log.Entries);
 
        await ToListAsync(stream);
        await ToListAsync(stream);
 
        Assert.Equal(2, log.Entries.Count(e => e == "b:enter"));
    }
 
    private sealed class TokenProbe : IStreamPipelineBehavior<CountTo, int>
    {
        public static CancellationToken Seen;
        public IAsyncEnumerable<int> Handle(CountTo request, StreamHandlerDelegate<int> next, CancellationToken cancellationToken)
        {
            Seen = cancellationToken;
            return next();
        }
    }
 
    [Fact]
    public async Task TheCreateStreamToken_ReachesBehaviors()
    {
        var (mediator, _, _) = Build(s => s.AddTransient<IStreamPipelineBehavior<CountTo, int>, TokenProbe>());
        using var cts = new CancellationTokenSource();
 
        await ToListAsync(mediator.CreateStream(new CountTo(1), cts.Token));
 
        Assert.Equal(cts.Token, TokenProbe.Seen);
    }
 
    private sealed record Faulty() : IStreamRequest<int>;
    private sealed class FaultyHandler : IStreamRequestHandler<Faulty, int>
    {
        public async IAsyncEnumerable<int> Handle(Faulty request, [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            yield return 1;
            await Task.Yield();
            throw new FormatException("boom");
        }
    }
 
    [Fact]
    public async Task HandlerException_SurfacesDuringEnumeration_NotAtCreate()
    {
        var (mediator, _, _) = Build(s => s.AddTransient<IStreamRequestHandler<Faulty, int>, FaultyHandler>());
 
        var stream = mediator.CreateStream(new Faulty());   // no throw yet
        var seen = new List<int>();
        var ex = await Assert.ThrowsAsync<FormatException>(async () => { await foreach (var i in stream) seen.Add(i); });
 
        Assert.Equal("boom", ex.Message);
        Assert.Equal(new[] { 1 }, seen);
    }
 
    [Fact]
    public async Task BreakingOutEarly_DisposesTheHandlersIterator()
    {
        var (mediator, log, _) = Build();
 
        await foreach (var i in mediator.CreateStream(new CountTo(10)))
        {
            if (i == 2) break;
        }
 
        Assert.Contains("handler:finally", log.Entries);
    }
 
    // ---- behaviors
 
    [Fact]
    public async Task Behaviors_RunInRegistrationOrder_FirstIsOutermost()
    {
        var (mediator, log, _) = Build(s =>
        {
            s.AddTransient<IStreamPipelineBehavior<CountTo, int>>(sp => new NamedStreamBehavior("outer", sp.GetRequiredService<StreamLog>()));
            s.AddTransient<IStreamPipelineBehavior<CountTo, int>>(sp => new NamedStreamBehavior("inner", sp.GetRequiredService<StreamLog>()));
        });
 
        await ToListAsync(mediator.CreateStream(new CountTo(1)));
 
        // Behaviors are entered outermost first (each one calls next() inside its own Handle)...
        Assert.Equal(new[] { "outer:enter", "inner:enter" }, log.Entries.Where(e => e.EndsWith(":enter")));
        // ...and an item flows from the handler through inner, then outer.
        Assert.Equal(new[] { "inner:item1", "outer:item1" }, log.Entries.Where(e => e.Contains(":item")));
    }
 
    [Fact]
    public async Task Behavior_CanFilter_AndTransform()
    {
        var (mediator, _, _) = Build(s =>
        {
            s.AddTransient<IStreamPipelineBehavior<CountTo, int>>(sp => new NamedStreamBehavior("f", sp.GetRequiredService<StreamLog>(), Evens));
            s.AddTransient<IStreamPipelineBehavior<CountTo, int>>(sp => new NamedStreamBehavior("t", sp.GetRequiredService<StreamLog>(), Times10));
        });
 
        // outer 'f' filters evens out of what inner 't' produced (10, 20, 30, 40): all even, so all kept.
        Assert.Equal(new[] { 10, 20, 30, 40 }, await ToListAsync(mediator.CreateStream(new CountTo(4))));
    }
 
    private static async IAsyncEnumerable<int> Evens(IAsyncEnumerable<int> source)
    {
        await foreach (var i in source) if (i % 2 == 0) yield return i;
    }
 
    private static async IAsyncEnumerable<int> Times10(IAsyncEnumerable<int> source)
    {
        await foreach (var i in source) yield return i * 10;
    }
 
    private sealed class ShortCircuit : IStreamPipelineBehavior<CountTo, int>
    {
        public IAsyncEnumerable<int> Handle(CountTo request, StreamHandlerDelegate<int> next, CancellationToken cancellationToken) => Single();
        private static async IAsyncEnumerable<int> Single() { await Task.Yield(); yield return -1; }
    }
 
    [Fact]
    public async Task Behavior_CanShortCircuit_WithoutRunningTheHandler()
    {
        var (mediator, log, _) = Build(s => s.AddTransient<IStreamPipelineBehavior<CountTo, int>, ShortCircuit>());
 
        Assert.Equal(new[] { -1 }, await ToListAsync(mediator.CreateStream(new CountTo(5))));
        Assert.DoesNotContain("handler:start", log.Entries);
    }
 
    [Fact]
    public async Task NullSequenceFromABehavior_IsAClearError_AtEnumeration()
    {
        var (mediator, _, _) = Build(s => s.AddTransient<IStreamPipelineBehavior<Silent, string>, NullStreamBehavior>());
 
        var stream = mediator.CreateStream(new Silent());
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => ToListAsync(stream));
        Assert.Contains("returned null", ex.Message);
    }
 
    // ---- registration scanning
 
    [Fact]
    public async Task Scanning_FindsStreamHandlers_AndOpenGenericStreamBehaviors()
    {
        OpenStreamBehavior<ScannedStream, int>.Hits = 0;
        var services = new ServiceCollection();
        services.AddSingleton(new StreamLog());
        services.AddTransitioMediator(typeof(ScannedStreamHandler).Assembly);
        var mediator = services.BuildServiceProvider().GetRequiredService<IMediator>();
 
        Assert.Equal(new[] { 0, 1, 2 }, await ToListAsync(mediator.CreateStream(new ScannedStream(3))));
        Assert.Equal(1, OpenStreamBehavior<ScannedStream, int>.Hits);
    }
 
    // ---- covariance parity with Send, independence from Send/Publish
 
    [Fact]
    public async Task ResponseWidening_ThroughCovariance_Works()
    {
        var (mediator, _, _) = Build(s => s.AddTransient<IStreamRequestHandler<WidenedStream, string>, WidenedHandler>());
        IStreamRequest<object> widened = new WidenedStream();
 
        // IStreamRequest<out T> is covariant: the same request can be created as IStreamRequest<object>.
        // That is a different (request, response) pair, which needs a handler registered for it.
        var ex = Assert.Throws<InvalidOperationException>(() => mediator.CreateStream(widened));
        Assert.Contains("IStreamRequestHandler<WidenedStream, Object>", ex.Message);
        Assert.Equal(new[] { "a" }, await ToListAsync(mediator.CreateStream(new WidenedStream())));
    }
 
    private sealed class WidenedHandler : IStreamRequestHandler<WidenedStream, string>
    {
        public async IAsyncEnumerable<string> Handle(WidenedStream request, [EnumeratorCancellation] CancellationToken cancellationToken)
        { await Task.Yield(); yield return "a"; }
    }
 
    [Fact]
    public async Task SendAndPublish_AreUnaffected()
    {
        var (mediator, _, _) = Build(s => s.AddTransient<IRequestHandler<Echo, string>, EchoHandler>());
        Assert.Equal("hi", await mediator.Send(new Echo("hi")));
        await mediator.Publish(new PingNotificationStub());
    }
 
    private sealed class PingNotificationStub : INotification { }
 
    // ---- other ISender implementations
 
    private sealed class LegacySender : ISender
    {
        public Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task Send(IRequest request, CancellationToken cancellationToken = default) => throw new NotImplementedException();
    }
 
    [Fact]
    public void ASenderWrittenBeforeStreaming_StillCompiles_AndRefusesStreams()
    {
        ISender sender = new LegacySender();
 
        Assert.Throws<NotSupportedException>(() => sender.CreateStream(new CountTo(1)));
        Assert.Throws<NotSupportedException>(() => sender.CreateStream((object)new CountTo(1)));
    }
 
    // ---- concurrency
 
    [Fact]
    public async Task ManyStreams_OnOneMediator_RunIndependently()
    {
        var (mediator, _, _) = Build();
 
        var results = await Task.WhenAll(Enumerable.Range(1, 40).Select(n => ToListAsync(mediator.CreateStream(new CountTo(n)))));
 
        for (var n = 1; n <= 40; n++)
            Assert.Equal(Enumerable.Range(1, n), results[n - 1]);
    }
}
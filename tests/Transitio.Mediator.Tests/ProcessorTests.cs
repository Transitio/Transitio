using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Transitio.Mediator;
using Xunit;
 
namespace Transitio.Mediator.Tests;
 
public class ProcessorTests
{
    // Request private to this class: the test assembly is scanned by other tests, so every scannable processor here
// either targets Probe (never sent elsewhere) or has no dependencies and records into an ambient sink that is
// null (a no-op) unless a test sets it.
    public sealed record Probe(string Message) : IRequest<string>;
 
    public static class Sink { public static readonly AsyncLocal<List<string>?> Current = new(); }
 
    public sealed class Trace { public List<string> Entries { get; } = new(); public CancellationToken? PreToken; public CancellationToken? PostToken; public CancellationToken? HandlerToken; public string? SeenResponse; public string? SeenRequest; }
 
    public sealed class Pre : IRequestPreProcessor<Probe>
    {
        private readonly Trace _t; private readonly string _n;
        public Pre(Trace t, string n) { _t = t; _n = n; }
        public Task Process(Probe request, CancellationToken cancellationToken)
        {
            _t.Entries.Add(_n + ":pre"); _t.PreToken = cancellationToken; _t.SeenRequest = request.Message;
            return Task.CompletedTask;
        }
    }
 
    public sealed class Post : IRequestPostProcessor<Probe, string>
    {
        private readonly Trace _t; private readonly string _n;
        public Post(Trace t, string n) { _t = t; _n = n; }
        public Task Process(Probe request, string response, CancellationToken cancellationToken)
        {
            _t.Entries.Add(_n + ":post"); _t.PostToken = cancellationToken; _t.SeenResponse = response; _t.SeenRequest = request.Message;
            return Task.CompletedTask;
        }
    }
 
    public sealed class ThrowingPre : IRequestPreProcessor<Probe>
    {
        public Task Process(Probe request, CancellationToken cancellationToken) => throw new InvalidOperationException("pre failed");
    }
 
    public sealed class ThrowingPost : IRequestPostProcessor<Probe, string>
    {
        public Task Process(Probe request, string response, CancellationToken cancellationToken) => throw new InvalidOperationException("post failed");
    }
 
    public sealed class ThrowingHandler : IRequestHandler<Probe, string>
    {
        public Task<string> Handle(Probe request, CancellationToken cancellationToken) => throw new InvalidOperationException("handler failed");
    }
 
    public sealed class TracingHandler : IRequestHandler<Probe, string>
    {
        private readonly Trace _t;
        public TracingHandler(Trace t) => _t = t;
        public Task<string> Handle(Probe request, CancellationToken cancellationToken) { _t.Entries.Add("handler"); _t.HandlerToken = cancellationToken; return Task.FromResult("Pong: " + request.Message); }
    }
 
    public sealed class Around : IPipelineBehavior<Probe, string>
    {
        private readonly Trace _t; private readonly string _n; private readonly bool _shortCircuit;
        public Around(Trace t, string n, bool shortCircuit = false) { _t = t; _n = n; _shortCircuit = shortCircuit; }
        public async Task<string> Handle(Probe request, RequestHandlerDelegate<string> next, CancellationToken cancellationToken)
        {
            _t.Entries.Add(_n + ":before");
            if (_shortCircuit) return "short";
            var r = await next();
            _t.Entries.Add(_n + ":after");
            return r.ToUpperInvariant();
        }
    }
 
    public sealed class AnyPre<TRequest> : IRequestPreProcessor<TRequest> where TRequest : notnull
    {
        public Task Process(TRequest request, CancellationToken cancellationToken) { Sink.Current.Value?.Add("any:" + typeof(TRequest).Name); return Task.CompletedTask; }
    }
 
    public sealed class AnyPost<TRequest, TResponse> : IRequestPostProcessor<TRequest, TResponse> where TRequest : notnull
    {
        public Task Process(TRequest request, TResponse response, CancellationToken cancellationToken) { Sink.Current.Value?.Add("anypost:" + typeof(TRequest).Name); return Task.CompletedTask; }
    }
 
    public sealed class VoidPre : IRequestPreProcessor<DoWork>
    {
        public Task Process(DoWork request, CancellationToken cancellationToken) { Sink.Current.Value?.Add("void:pre"); return Task.CompletedTask; }
    }
 
    public sealed class VoidPost : IRequestPostProcessor<DoWork, Unit>
    {
        public Task Process(DoWork request, Unit response, CancellationToken cancellationToken) { Sink.Current.Value?.Add("void:post"); return Task.CompletedTask; }
    }
 
    public sealed record Other(int N) : IRequest<int>;
 
    public sealed class OtherHandler : IRequestHandler<Other, int>
    {
        public Task<int> Handle(Other request, CancellationToken cancellationToken) => Task.FromResult(request.N);
    }
 
    private static (ServiceCollection Services, Trace Trace) Setup()
    {
        var trace = new Trace();
        var services = new ServiceCollection();
        services.AddSingleton(trace);
        services.AddTransitioMediator();
        services.AddTransient<IRequestHandler<Probe, string>, TracingHandler>();
        return (services, trace);
    }
 
    private static IMediator Mediator(ServiceCollection s) => s.BuildServiceProvider().GetRequiredService<IMediator>();
 
    [Fact]
    public async Task Order_IsBehaviorsThenPreThenHandlerThenPostThenBehaviors()
    {
        var (s, t) = Setup();
        s.AddTransient<IPipelineBehavior<Probe, string>>(_ => new Around(t, "A"));
        s.AddTransient<IPipelineBehavior<Probe, string>>(_ => new Around(t, "B"));
        s.AddTransient<IRequestPreProcessor<Probe>>(_ => new Pre(t, "p1"));
        s.AddTransient<IRequestPostProcessor<Probe, string>>(_ => new Post(t, "q1"));
 
        var result = await Mediator(s).Send(new Probe("x"));
 
        Assert.Equal(new[] { "A:before", "B:before", "p1:pre", "handler", "q1:post", "B:after", "A:after" }, t.Entries);
        Assert.Equal("PONG: X", result);
    }
 
    [Fact]
    public async Task Post_SeesTheHandlersResponse_BeforeOuterBehaviorsTransformIt()
    {
        var (s, t) = Setup();
        s.AddTransient<IPipelineBehavior<Probe, string>>(_ => new Around(t, "A"));
        s.AddTransient<IRequestPostProcessor<Probe, string>>(_ => new Post(t, "q"));
 
        await Mediator(s).Send(new Probe("x"));
 
        Assert.Equal("Pong: x", t.SeenResponse);
        Assert.Equal("x", t.SeenRequest);
    }
 
    [Fact]
    public async Task MultipleProcessors_RunInRegistrationOrder()
    {
        var (s, t) = Setup();
        s.AddTransient<IRequestPreProcessor<Probe>>(_ => new Pre(t, "p1"));
        s.AddTransient<IRequestPreProcessor<Probe>>(_ => new Pre(t, "p2"));
        s.AddTransient<IRequestPostProcessor<Probe, string>>(_ => new Post(t, "q1"));
        s.AddTransient<IRequestPostProcessor<Probe, string>>(_ => new Post(t, "q2"));
 
        await Mediator(s).Send(new Probe("x"));
 
        Assert.Equal(new[] { "p1:pre", "p2:pre", "handler", "q1:post", "q2:post" }, t.Entries);
    }
 
    [Fact]
    public async Task PreProcessorException_SkipsHandlerAndPostProcessors_AndPropagates()
    {
        var (s, t) = Setup();
        s.AddTransient<IRequestPreProcessor<Probe>, ThrowingPre>();
        s.AddTransient<IRequestPostProcessor<Probe, string>>(_ => new Post(t, "q"));
 
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Mediator(s).Send(new Probe("x")));
 
        Assert.Equal("pre failed", ex.Message);
        Assert.Empty(t.Entries);
    }
 
    [Fact]
    public async Task LaterPreProcessors_DoNotRun_AfterAnEarlierOneThrows()
    {
        var (s, t) = Setup();
        s.AddTransient<IRequestPreProcessor<Probe>, ThrowingPre>();
        s.AddTransient<IRequestPreProcessor<Probe>>(_ => new Pre(t, "late"));
 
        await Assert.ThrowsAsync<InvalidOperationException>(() => Mediator(s).Send(new Probe("x")));
 
        Assert.Empty(t.Entries);
    }
 
    [Fact]
    public async Task HandlerException_SkipsPostProcessors()
    {
        var (s, t) = Setup();
        s.Replace(ServiceDescriptor.Transient<IRequestHandler<Probe, string>, ThrowingHandler>());
        s.AddTransient<IRequestPostProcessor<Probe, string>>(_ => new Post(t, "q"));
 
        await Assert.ThrowsAsync<InvalidOperationException>(() => Mediator(s).Send(new Probe("x")));
 
        Assert.Empty(t.Entries);
    }
 
    [Fact]
    public async Task PostProcessorException_Propagates_AndLaterPostProcessorsDoNotRun()
    {
        var (s, t) = Setup();
        s.AddTransient<IRequestPostProcessor<Probe, string>, ThrowingPost>();
        s.AddTransient<IRequestPostProcessor<Probe, string>>(_ => new Post(t, "late"));
 
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Mediator(s).Send(new Probe("x")));
 
        Assert.Equal("post failed", ex.Message);
        Assert.Equal(new[] { "handler" }, t.Entries);
    }
 
    [Fact]
    public async Task ShortCircuitingBehavior_SkipsProcessorsAndHandler()
    {
        var (s, t) = Setup();
        s.AddTransient<IPipelineBehavior<Probe, string>>(_ => new Around(t, "A", shortCircuit: true));
        s.AddTransient<IRequestPreProcessor<Probe>>(_ => new Pre(t, "p"));
        s.AddTransient<IRequestPostProcessor<Probe, string>>(_ => new Post(t, "q"));
 
        var result = await Mediator(s).Send(new Probe("x"));
 
        Assert.Equal("short", result);
        Assert.Equal(new[] { "A:before" }, t.Entries);
    }
 
    [Fact]
    public async Task CancellationToken_ReachesBothProcessors()
    {
        var (s, t) = Setup();
        s.AddTransient<IRequestPreProcessor<Probe>>(_ => new Pre(t, "p"));
        s.AddTransient<IRequestPostProcessor<Probe, string>>(_ => new Post(t, "q"));
        using var cts = new CancellationTokenSource();
 
        await Mediator(s).Send(new Probe("x"), cts.Token);
 
        Assert.Equal(cts.Token, t.PreToken);
        Assert.Equal(cts.Token, t.PostToken);
        Assert.Equal(cts.Token, t.HandlerToken);
    }
 
    [Fact]
    public async Task ClosedProcessor_OnlyAppliesToItsRequest()
    {
        var (s, t) = Setup();
        s.AddTransient<IRequestHandler<DoWork, Unit>>(_ => new DoWorkHandler(new DoWorkLog()));
        s.AddTransient<IRequestPreProcessor<Probe>>(_ => new Pre(t, "p"));
 
        await Mediator(s).Send(new DoWork("w"));
 
        Assert.Empty(t.Entries);
    }
 
    [Fact]
    public async Task OpenGenericProcessors_ApplyToEveryRequest_AndAreFoundByTheScan()
    {
        var trace = new Trace();
        var services = new ServiceCollection();
        services.AddSingleton(trace);
        services.AddSingleton(new DoWorkLog());
        services.AddSingleton(new PipelineTrace());
        Sink.Current.Value = trace.Entries;
        services.AddTransitioMediator(typeof(ProcessorTests).Assembly);
        var mediator = services.BuildServiceProvider().GetRequiredService<IMediator>();
 
        await mediator.Send(new Other(1));
        await mediator.Send(new DoWork("w"));
 
        Assert.Contains("any:Other", trace.Entries);
        Assert.Contains("anypost:Other", trace.Entries);
        Assert.Contains("any:DoWork", trace.Entries);
        Assert.Contains("anypost:DoWork", trace.Entries);
    }
 
    [Fact]
    public async Task Scan_RegistersClosedProcessors_AndRepeatedScansDoNotDuplicate()
    {
        var trace = new Trace();
        var services = new ServiceCollection();
        services.AddSingleton(trace);
        services.AddSingleton(new DoWorkLog());
        services.AddSingleton(new PipelineTrace());
        Sink.Current.Value = trace.Entries;
        services.AddTransitioMediator(typeof(ProcessorTests).Assembly);
        services.AddTransitioMediator(typeof(ProcessorTests).Assembly);
        var mediator = services.BuildServiceProvider().GetRequiredService<IMediator>();
 
        await mediator.Send(new DoWork("w"));
 
        Assert.Equal(1, trace.Entries.Count(e => e == "void:pre"));
        Assert.Equal(1, trace.Entries.Count(e => e == "void:post"));
        Assert.Equal(1, trace.Entries.Count(e => e == "any:DoWork"));
    }
 
    [Fact]
    public async Task VoidRequests_RunProcessors_WithUnitAsTheResponse()
    {
        var trace = new Trace();
        var services = new ServiceCollection();
        services.AddSingleton(trace);
        services.AddTransitioMediator();
        services.AddTransient<IRequestHandler<DoWork, Unit>>(_ => new DoWorkHandler(new DoWorkLog()));
        Sink.Current.Value = trace.Entries;
        services.AddTransient<IRequestPreProcessor<DoWork>, VoidPre>();
        services.AddTransient<IRequestPostProcessor<DoWork, Unit>, VoidPost>();
 
        await services.BuildServiceProvider().GetRequiredService<IMediator>().Send(new DoWork("w"));
 
        Assert.Equal(new[] { "void:pre", "void:post" }, trace.Entries);
    }
 
    [Fact]
    public async Task WithoutProcessors_BehaviorIsUnchanged()
    {
        var (s, t) = Setup();
 
        Assert.Equal("Pong: x", await Mediator(s).Send(new Probe("x")));
        Assert.Equal(new[] { "handler" }, t.Entries);
    }
}
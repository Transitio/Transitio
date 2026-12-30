using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using Transitio.Mediator;
using Xunit;
 
namespace Transitio.Mediator.Tests;
 
public class WrapperCacheTests
{
    private static IMediator Build()
    {
        var services = new ServiceCollection();
        services.AddTransitioMediator();
        services.AddTransient<IRequestHandler<DualResponseRequest, string>, DualResponseHandler>();
        return services.BuildServiceProvider().GetRequiredService<IMediator>();
    }
 
    [Fact]
    public async Task SameRequestType_WithAnotherResponseType_FirstFailsCleanly_ThenTheRealOneStillWorks()
    {
        var mediator = Build();
 
        // Widened response type: no handler is registered for <DualResponseRequest, object>.
        await Assert.ThrowsAsync<InvalidOperationException>(() => mediator.Send<object>(new DualResponseRequest()));
 
        Assert.Equal("ok", await mediator.Send<string>(new DualResponseRequest()));
    }
 
    [Fact]
    public async Task SameRequestType_RealResponseFirst_ThenWidened_ThrowsNoHandler_NotInvalidCast()
    {
        var mediator = Build();
 
        Assert.Equal("ok", await mediator.Send<string>(new DualResponseRequest()));
 
        await Assert.ThrowsAsync<InvalidOperationException>(() => mediator.Send<object>(new DualResponseRequest()));
    }
}
 
public class PartiallyOpenBehaviorTests
{
    private static readonly Assembly Tests = typeof(PartiallyOpenBehaviorTests).Assembly;
 
    private static IServiceCollection WithBehaviors(PartialLog? log = null)
    {
        var services = new ServiceCollection();
        services.AddTransitioMediator(Tests);
        services.AddTransitioPipelineBehavior(typeof(MarkingStringBehavior<>), Tests);
        services.AddTransitioPipelineBehavior(typeof(MarkingVoidBehavior<>), Tests);
        services.AddSingleton(log ?? new PartialLog());
        return services;
    }
 
    [Fact]
    public async Task Helper_ClosesABehaviorGenericOnlyInTRequest_OverTheMatchingRequests()
    {
        var mediator = WithBehaviors().BuildServiceProvider().GetRequiredService<IMediator>();
 
        Assert.Equal("handled|marked", await mediator.Send(new MarkedStringRequest()));
    }
 
    [Fact]
    public async Task Helper_WorksForVoidRequests_ResponseUnit()
    {
        var log = new PartialLog();
        var mediator = WithBehaviors(log).BuildServiceProvider().GetRequiredService<IMediator>();
 
        await mediator.Send(new MarkedVoidRequest());
 
        Assert.Equal(new[] { "behavior-before", "handler", "behavior-after" }, log.Entries);
    }
 
    [Fact]
    public void Scan_AloneStillDoesNotRegisterPartiallyOpenBehaviors()
    {
        // Registering these implicitly would change what existing apps run, so it stays opt-in.
        var services = new ServiceCollection();
        services.AddTransitioMediator(Tests);
 
        Assert.DoesNotContain(services, d => d.ServiceType == typeof(IPipelineBehavior<MarkedStringRequest, string>));
    }
 
    [Fact]
    public void Helper_SkipsRequestsThatViolateTheBehaviorsConstraints()
    {
        // Ping returns string but isn't an IPartialMarker, so the marking behavior must not be registered for it.
        var services = WithBehaviors();
 
        Assert.DoesNotContain(services, d => d.ServiceType == typeof(IPipelineBehavior<Ping, string>)
                                             && d.ImplementationType is { IsGenericType: true } t
                                             && t.GetGenericTypeDefinition() == typeof(MarkingStringBehavior<>));
        Assert.Contains(services, d => d.ServiceType == typeof(IPipelineBehavior<MarkedStringRequest, string>));
    }
 
    [Fact]
    public void Helper_CalledTwice_DoesNotRegisterTwice()
    {
        var services = WithBehaviors();
        services.AddTransitioPipelineBehavior(typeof(MarkingStringBehavior<>), Tests);
 
        Assert.Single(services, d => d.ServiceType == typeof(IPipelineBehavior<MarkedStringRequest, string>));
    }
 
    [Fact]
    public void Helper_HonoursTheLifetime()
    {
        var services = new ServiceCollection();
        services.AddTransitioPipelineBehavior(typeof(MarkingStringBehavior<>), ServiceLifetime.Singleton, Tests);
 
        Assert.Equal(ServiceLifetime.Singleton,
            services.Single(d => d.ServiceType == typeof(IPipelineBehavior<MarkedStringRequest, string>)).Lifetime);
    }
 
    [Fact]
    public void Helper_AcceptsAFullyOpenBehavior_AsAnOpenGenericRegistration()
    {
        var services = new ServiceCollection();
        services.AddTransitioPipelineBehavior(typeof(FullyOpenProbeBehavior<,>));
 
        Assert.Contains(services, d => d.ServiceType == typeof(IPipelineBehavior<,>) && d.ImplementationType == typeof(FullyOpenProbeBehavior<,>));
    }
 
    [Fact]
    public void Helper_RejectsTypesItCannotRegister()
    {
        var services = new ServiceCollection();
 
        Assert.Throws<ArgumentNullException>(() => services.AddTransitioPipelineBehavior(null!));
        Assert.Throws<ArgumentException>(() => services.AddTransitioPipelineBehavior(typeof(string)));                    // not generic
        Assert.Throws<ArgumentException>(() => services.AddTransitioPipelineBehavior(typeof(List<>)));                    // not a behavior
        Assert.Throws<ArgumentException>(() => services.AddTransitioPipelineBehavior(typeof(MarkingStringBehavior<>)));   // partial form needs request assemblies
        Assert.Throws<ArgumentException>(() => services.AddTransitioPipelineBehavior(typeof(UnusedParameterBehavior<>), typeof(Ping).Assembly));  // the parameter isn't TRequest
    }
}
 
public class ParallelPublishTests
{
    private static async Task<bool> CompletesWithin(Task task, TimeSpan time)
        => await Task.WhenAny(task, Task.Delay(time)) == task;
 
    private static ServiceProvider Build(NotificationPublishStrategy? strategy, Action<IServiceCollection> register)
    {
        var services = new ServiceCollection();
        if (strategy is { } s)
            services.AddTransitioMediator(o => o.PublishStrategy = s);
        else
            services.AddTransitioMediator();
        register(services);
        return services.BuildServiceProvider();
    }
 
    private static void Rendezvous(IServiceCollection s, Rendezvous r)
    {
        s.AddSingleton(r);
        s.AddTransient<INotificationHandler<ParallelPing>, RendezvousHandlerA>();
        s.AddTransient<INotificationHandler<ParallelPing>, RendezvousHandlerB>();
    }
 
    [Fact]
    public async Task Parallel_ObjectOverload_UnderConcurrentPublishers_CollectsEachFailureOnce()
    {
        var log = new NotificationLog();
        var mediator = Build(NotificationPublishStrategy.Parallel, s =>
        {
            s.AddSingleton(log);
            s.AddTransient<INotificationHandler<ParallelFailing>, AsyncThrowingHandler>();
            s.AddTransient<INotificationHandler<ParallelFailing>, SurvivorHandler>();
        }).GetRequiredService<IMediator>();
 
        var tasks = Enumerable.Range(0, 200).Select(_ => Task.Run(async () =>
        {
            var ex = await Assert.ThrowsAsync<AggregateException>(() => mediator.Publish((object)new ParallelFailing()));
            Assert.Single(ex.InnerExceptions);
        }));
        await Task.WhenAll(tasks);
        Assert.Equal(200, log.Entries.Count(e => e == "survivor"));
    }
 
    [Fact]
    public async Task Parallel_CancellationAndAHandlerFailureAreBothReported()
    {
        using var cts = new CancellationTokenSource();
        var log = new NotificationLog();
        var sp = new ServiceCollection();
        sp.AddTransitioMediator(o => o.PublishStrategy = NotificationPublishStrategy.Parallel);
        sp.AddSingleton(log);
        sp.AddTransient<INotificationHandler<WaitsForCancellation>, CancellableHandler>();
        sp.AddTransient<INotificationHandler<WaitsForCancellation>, ThrowsOnCancelHandler>();
        var mediator = sp.BuildServiceProvider().GetRequiredService<IMediator>();
        var publish = mediator.Publish(new WaitsForCancellation(), cts.Token);
        cts.Cancel();
        var ex = await Assert.ThrowsAsync<AggregateException>(() => publish);
        Assert.Equal(2, ex.InnerExceptions.Count);
    }
 
    [Fact]
    public async Task Parallel_StartsAllHandlersBeforeAwaitingAny()
    {
        var r = new Rendezvous();
        var mediator = Build(NotificationPublishStrategy.Parallel, s => Rendezvous(s, r)).GetRequiredService<IMediator>();
 
        // Each handler waits for the other, so this can only finish if both are running at once.
        Assert.True(await CompletesWithin(mediator.Publish(new ParallelPing()), TimeSpan.FromSeconds(10)));
        Assert.Equal(2, r.Entries.Count);
    }
 
    [Theory]
    [InlineData(null)]
    [InlineData(NotificationPublishStrategy.Sequential)]
    public async Task Sequential_IsTheDefault_AndRunsHandlersOneAtATime(NotificationPublishStrategy? strategy)
    {
        var r = new Rendezvous();
        var mediator = Build(strategy, s => Rendezvous(s, r)).GetRequiredService<IMediator>();
 
        var publish = mediator.Publish(new ParallelPing());
 
        // Handler A waits for B, which hasn't started: stuck by design in sequential mode.
        Assert.False(await CompletesWithin(publish, TimeSpan.FromMilliseconds(300)));
        Assert.Equal(new[] { "A" }, r.Entries);
 
        r.B.TrySetResult();   // release it so the test doesn't leave a dangling task
        await publish;
    }
 
    [Fact]
    public async Task Parallel_CollectsEveryFailure_SyncAndAsync_AndStillRunsTheRest()
    {
        var log = new NotificationLog();
        var mediator = Build(NotificationPublishStrategy.Parallel, s =>
        {
            s.AddSingleton(log);
            s.AddTransient<INotificationHandler<ParallelFailing>, SyncThrowingHandler>();
            s.AddTransient<INotificationHandler<ParallelFailing>, AsyncThrowingHandler>();
            s.AddTransient<INotificationHandler<ParallelFailing>, SurvivorHandler>();
        }).GetRequiredService<IMediator>();
 
        var ex = await Assert.ThrowsAsync<AggregateException>(() => mediator.Publish(new ParallelFailing()));
 
        Assert.Equal(2, ex.InnerExceptions.Count);
        Assert.Contains(ex.InnerExceptions, e => e is InvalidOperationException { Message: "sync" });
        Assert.Contains(ex.InnerExceptions, e => e is ArgumentException { Message: "async" });
        Assert.Contains("survivor", log.Entries);
    }
 
    [Theory]
    [InlineData(NotificationPublishStrategy.Sequential)]
    [InlineData(NotificationPublishStrategy.Parallel)]
    public async Task HandlerReturningNullTask_IsReportedAsAFailure_AndTheRestStillRun(NotificationPublishStrategy strategy)
    {
        var log = new NotificationLog();
        var mediator = Build(strategy, s =>
        {
            s.AddSingleton(log);
            s.AddTransient<INotificationHandler<ParallelFailing>, NullTaskHandler>();
            s.AddTransient<INotificationHandler<ParallelFailing>, SurvivorHandler>();
        }).GetRequiredService<IMediator>();
 
        var ex = await Assert.ThrowsAsync<AggregateException>(() => mediator.Publish(new ParallelFailing()));
 
        Assert.Single(ex.InnerExceptions);
        Assert.Contains("survivor", log.Entries);
    }
 
    [Theory]
    [InlineData(NotificationPublishStrategy.Sequential)]
    [InlineData(NotificationPublishStrategy.Parallel)]
    public async Task Cancellation_IsReportedTheSameWay_InBothStrategies(NotificationPublishStrategy strategy)
    {
        var mediator = Build(strategy, s => s.AddTransient<INotificationHandler<WaitsForCancellation>, CancellableHandler>())
            .GetRequiredService<IMediator>();
 
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));
        var ex = await Assert.ThrowsAsync<AggregateException>(() => mediator.Publish(new WaitsForCancellation(), cts.Token));
 
        Assert.Single(ex.InnerExceptions);
        Assert.IsAssignableFrom<OperationCanceledException>(ex.InnerExceptions[0]);
    }
 
    [Fact]
    public async Task Parallel_WithNoHandlers_IsANoOp()
    {
        var mediator = Build(NotificationPublishStrategy.Parallel, _ => { }).GetRequiredService<IMediator>();
        await mediator.Publish(new Unheard());
    }
 
    [Fact]
    public async Task Options_AreNotResetByALaterPlainRegistration()
    {
        var r = new Rendezvous();
        var services = new ServiceCollection();
        services.AddTransitioMediator(o => o.PublishStrategy = NotificationPublishStrategy.Parallel);
        services.AddTransitioMediator();   // e.g. a second module calling the plain overload
        Rendezvous(services, r);
        var mediator = services.BuildServiceProvider().GetRequiredService<IMediator>();
 
        Assert.True(await CompletesWithin(mediator.Publish(new ParallelPing()), TimeSpan.FromSeconds(10)));
    }
 
    [Fact]
    public async Task ConfiguringTwice_TheLastConfigurationWins()
    {
        var r = new Rendezvous();
        var services = new ServiceCollection();
        services.AddTransitioMediator(o => o.PublishStrategy = NotificationPublishStrategy.Sequential);
        services.AddTransitioMediator(o => o.PublishStrategy = NotificationPublishStrategy.Parallel);
        Rendezvous(services, r);
        var mediator = services.BuildServiceProvider().GetRequiredService<IMediator>();
 
        Assert.True(await CompletesWithin(mediator.Publish(new ParallelPing()), TimeSpan.FromSeconds(10)));
    }
 
    [Fact]
    public void OptionsOverload_RejectsNullArguments_AndKeepsAssemblyScanning()
    {
        var services = new ServiceCollection();
        Assert.Throws<ArgumentNullException>(() => services.AddTransitioMediator((Action<MediatorOptions>)null!));
 
        services.AddTransitioMediator(o => o.PublishStrategy = NotificationPublishStrategy.Parallel, ServiceLifetime.Singleton, typeof(ParallelPing).Assembly);
        Assert.Contains(services, d => d.ServiceType == typeof(INotificationHandler<ParallelPing>));
        Assert.Equal(ServiceLifetime.Singleton, services.First(d => d.ServiceType == typeof(IMediator)).Lifetime);
    }
}
using System.Runtime.CompilerServices;
using Microsoft.Extensions.DependencyInjection;
using Transitio.Mediator;
using Xunit;
 
namespace Transitio.Mediator.Tests;
 
// Regression tests for defects found while reviewing streaming requests.
public sealed record ReviewStream(int Max) : IStreamRequest<int>;
 
public sealed class ReviewStreamProbe
{
    public bool? HandlerTokenCanBeCancelled;
    public int Yielded;
}
 
public sealed class ReviewStreamHandler : IStreamRequestHandler<ReviewStream, int>
{
    private readonly ReviewStreamProbe _probe;
    public ReviewStreamHandler(ReviewStreamProbe probe) => _probe = probe;
 
    public async IAsyncEnumerable<int> Handle(ReviewStream request, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        _probe.HandlerTokenCanBeCancelled = cancellationToken.CanBeCancelled();
        for (var i = 1; i <= request.Max; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await Task.Yield();
            _probe.Yielded++;
            yield return i;
        }
    }
}
 
internal static class TokenExtensions
{
    public static bool CanBeCancelled(this CancellationToken token) => token.CanBeCanceled;
}
 
// The CountingBehavior shape from the docs: enumerates next() with a plain await foreach.
public sealed class ReviewCountingBehavior : IStreamPipelineBehavior<ReviewStream, int>
{
    public IAsyncEnumerable<int> Handle(ReviewStream request, StreamHandlerDelegate<int> next, CancellationToken cancellationToken)
        => Count(next());
 
    private static async IAsyncEnumerable<int> Count(IAsyncEnumerable<int> source)
    {
        await foreach (var item in source)
            yield return item;
    }
}
 
public sealed class ReviewNullInnerBehavior : IStreamPipelineBehavior<ReviewStream, int>
{
    public IAsyncEnumerable<int> Handle(ReviewStream request, StreamHandlerDelegate<int> next, CancellationToken cancellationToken)
        => null!;
}
 
public class StreamingReviewTests
{
    private static (IMediator Mediator, ReviewStreamProbe Probe) Build(Action<IServiceCollection>? configure = null)
    {
        var probe = new ReviewStreamProbe();
        var services = new ServiceCollection();
        services.AddSingleton(probe);
        services.AddTransitioMediator();
        services.AddTransient<IStreamRequestHandler<ReviewStream, int>, ReviewStreamHandler>();
        configure?.Invoke(services);
        return (services.BuildServiceProvider().GetRequiredService<IMediator>(), probe);
    }
 
    [Fact]
    public async Task TheEnumeratorToken_ReachesTheHandler_ThroughABehaviorThatEnumeratesNext()
    {
        var (mediator, probe) = Build(s => s.AddTransient<IStreamPipelineBehavior<ReviewStream, int>, ReviewCountingBehavior>());
        using var cts = new CancellationTokenSource();
        var seen = 0;
 
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (var _ in mediator.CreateStream(new ReviewStream(10)).WithCancellation(cts.Token))
                if (++seen == 2) cts.Cancel();
        });
 
        Assert.Equal(2, seen);
        Assert.True(probe.HandlerTokenCanBeCancelled);
    }
 
    [Fact]
    public async Task TheEnumeratorToken_ReachesTheHandler_ThroughTheObjectOverloadToo()
    {
        var (mediator, _) = Build(s => s.AddTransient<IStreamPipelineBehavior<ReviewStream, int>, ReviewCountingBehavior>());
        using var cts = new CancellationTokenSource();
        var seen = 0;
 
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (var _ in mediator.CreateStream((object)new ReviewStream(10)).WithCancellation(cts.Token))
                if (++seen == 2) cts.Cancel();
        });
 
        Assert.Equal(2, seen);
    }
 
    [Fact]
    public async Task BothTokens_AreCombined_WhenCreateStreamAndWithCancellationEachPassOne()
    {
        var (mediator, _) = Build(s => s.AddTransient<IStreamPipelineBehavior<ReviewStream, int>, ReviewCountingBehavior>());
        using var created = new CancellationTokenSource();
        using var enumerated = new CancellationTokenSource();
        var seen = 0;
 
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (var _ in mediator.CreateStream(new ReviewStream(10), created.Token).WithCancellation(enumerated.Token))
                if (++seen == 2) created.Cancel();
        });
 
        Assert.Equal(2, seen);
    }
 
    [Fact]
    public async Task ARepeatedEnumeration_StillRunsThePipelineAgain()
    {
        var (mediator, probe) = Build();
        var stream = mediator.CreateStream(new ReviewStream(2));
 
        await foreach (var _ in stream) { }
        await foreach (var _ in stream) { }
 
        Assert.Equal(4, probe.Yielded);
    }
 
    [Fact]
    public async Task ANullSequenceFromAnInnerLayer_IsReportedClearly()
    {
        var (mediator, _) = Build(s =>
        {
            s.AddTransient<IStreamPipelineBehavior<ReviewStream, int>, ReviewCountingBehavior>();
            s.AddTransient<IStreamPipelineBehavior<ReviewStream, int>, ReviewNullInnerBehavior>();
        });
 
        var e = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
        {
            await foreach (var _ in mediator.CreateStream(new ReviewStream(1))) { }
        });
 
        Assert.Contains("null", e.Message);
    }
}
using System.Runtime.CompilerServices;
using Microsoft.Extensions.DependencyInjection;
 
namespace Transitio.Mediator;
 
// Mirror of RequestHandlerWrapper for stream requests: one closed wrapper per (request, response) pair,
// cached on the mediator.
internal abstract class StreamHandlerWrapperBase
{
    public abstract IAsyncEnumerable<object?> CreateBoxed(
        object request, IServiceProvider serviceProvider, CancellationToken cancellationToken);
}
 
internal abstract class StreamHandlerWrapperBase<TResponse> : StreamHandlerWrapperBase
{
    public abstract IAsyncEnumerable<TResponse> Create(
        object request, IServiceProvider serviceProvider, CancellationToken cancellationToken);
}
 
internal sealed class StreamHandlerWrapper<TRequest, TResponse> : StreamHandlerWrapperBase<TResponse>
    where TRequest : IStreamRequest<TResponse>
{
    public override IAsyncEnumerable<TResponse> Create(
        object request, IServiceProvider serviceProvider, CancellationToken cancellationToken)
    {
        var typed = (TRequest)request;
 
        // Resolved now, so a missing handler fails at the CreateStream call and not on the first MoveNext.
        var handler = serviceProvider.GetService<IStreamRequestHandler<TRequest, TResponse>>();
        if (handler == null)
            throw new InvalidOperationException(
                $"No handler registered for stream request '{typeof(TRequest)}'. Register an " +
                $"IStreamRequestHandler<{typeof(TRequest).Name}, {typeof(TResponse).Name}> via AddTransitioMediator.");
 
        // The pipeline is built per enumeration, from the token that enumeration runs with: the one given to
        // CreateStream combined with the one given to WithCancellation / GetAsyncEnumerator. Every layer receives it,
        // including a behavior that enumerates next() with a plain await foreach.
        Func<CancellationToken, IAsyncEnumerable<TResponse>> handlerCall = token => handler.Handle(typed, token);
 
        // Same folding as Send: first-registered behavior ends up outermost.
        var behaviors = serviceProvider
            .GetServices<IStreamPipelineBehavior<TRequest, TResponse>>()
            .Reverse()
            .ToArray();
 
        var pipeline = behaviors.Aggregate(
            handlerCall,
            (next, behavior) => token => behavior.Handle(typed, () => StreamGuard.NotNull(next(token)), token));
 
        return new DeferredStream<TResponse>(pipeline, cancellationToken);
    }
 
    public override IAsyncEnumerable<object?> CreateBoxed(
        object request, IServiceProvider serviceProvider, CancellationToken cancellationToken)
        => Box(Create(request, serviceProvider, cancellationToken));
 
    private static async IAsyncEnumerable<object?> Box(
        IAsyncEnumerable<TResponse> source, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await foreach (var item in source.WithCancellation(cancellationToken).ConfigureAwait(false))
            yield return item;
    }
}
 
internal static class StreamGuard
{
    public static IAsyncEnumerable<T> NotNull<T>(IAsyncEnumerable<T>? sequence)
        => sequence ?? throw new InvalidOperationException(
            $"A stream handler or pipeline behavior for '{typeof(T)}' returned null instead of a sequence.");
}
 
// The pipeline (behaviors and handler) is invoked when enumeration starts, once per enumeration, so creating
// the stream runs no user code and enumerating it twice runs it twice.
internal sealed class DeferredStream<TResponse> : IAsyncEnumerable<TResponse>
{
    private readonly Func<CancellationToken, IAsyncEnumerable<TResponse>> _pipeline;
    private readonly CancellationToken _created;
 
    public DeferredStream(Func<CancellationToken, IAsyncEnumerable<TResponse>> pipeline, CancellationToken created)
    {
        _pipeline = pipeline;
        _created = created;
    }
 
    public IAsyncEnumerator<TResponse> GetAsyncEnumerator(CancellationToken cancellationToken = default)
        => Run(_pipeline, _created, cancellationToken).GetAsyncEnumerator(cancellationToken);
 
    private static async IAsyncEnumerable<TResponse> Run(
        Func<CancellationToken, IAsyncEnumerable<TResponse>> pipeline, CancellationToken created, [EnumeratorCancellation] CancellationToken enumerator)
    {
        using var linked = created.CanBeCanceled && enumerator.CanBeCanceled
            ? CancellationTokenSource.CreateLinkedTokenSource(created, enumerator)
            : null;
        var token = linked?.Token ?? (created.CanBeCanceled ? created : enumerator);
 
        var stream = StreamGuard.NotNull(pipeline(token));
        await foreach (var item in stream.WithCancellation(token).ConfigureAwait(false))
            yield return item;
    }
}
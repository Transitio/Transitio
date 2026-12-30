namespace Transitio.Mediator;
 
/// <summary>
/// Continuation that produces the stream of the next behavior in the pipeline, or of the stream handler itself
/// when no behaviors remain.
/// </summary>
public delegate IAsyncEnumerable<TResponse> StreamHandlerDelegate<TResponse>();
 
/// <summary>
/// Wraps a stream request to add cross-cutting behavior (logging, counting, filtering, ...). Behaviors run in
/// registration order around the handler, the first registered outermost. They are separate from
/// <see cref="IPipelineBehavior{TRequest,TResponse}"/>, which does not apply to streams. A behavior returns the
/// sequence to enumerate: <c>next()</c> unchanged, a transformed or filtered version of it, or its own.
/// </summary>
public interface IStreamPipelineBehavior<in TRequest, TResponse>
    where TRequest : IStreamRequest<TResponse>
{
    /// <summary>Returns the stream for the request, usually by wrapping <paramref name="next"/>.</summary>
    IAsyncEnumerable<TResponse> Handle(
        TRequest request,
        StreamHandlerDelegate<TResponse> next,
        CancellationToken cancellationToken);
}
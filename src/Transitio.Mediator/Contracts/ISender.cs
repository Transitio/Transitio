namespace Transitio.Mediator;
 
/// <summary>
/// Sends requests to their single handler, running any registered pipeline behaviors first.
/// </summary>
public interface ISender
{
    /// <summary>
    /// Sends a request to its <see cref="IRequestHandler{TRequest,TResponse}"/> and returns the response.
    /// </summary>
    Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellationToken = default);
 
    /// <summary>Sends a void request to its handler.</summary>
    Task Send(IRequest request, CancellationToken cancellationToken = default);
 
    /// <summary>
    /// Creates the stream for a request. A null request, or one without a registered
    /// <see cref="IStreamRequestHandler{TRequest,TResponse}"/>, throws here; nothing else runs until the returned
    /// sequence is enumerated, and each enumeration runs the pipeline again.
    /// The default implementation throws <see cref="NotSupportedException"/>, so sender implementations written
    /// before streaming existed keep compiling; the built-in mediator overrides it.
    /// </summary>
    IAsyncEnumerable<TResponse> CreateStream<TResponse>(IStreamRequest<TResponse> request, CancellationToken cancellationToken = default)
        => throw new NotSupportedException($"{GetType()} does not support stream requests.");
 
    /// <summary>
    /// Creates the stream for a request whose static type is not known at the call site; its runtime type must
    /// implement exactly one <c>IStreamRequest&lt;T&gt;</c>. Items are returned as <see cref="object"/>.
    /// </summary>
    IAsyncEnumerable<object?> CreateStream(object request, CancellationToken cancellationToken = default)
        => throw new NotSupportedException($"{GetType()} does not support stream requests.");
}
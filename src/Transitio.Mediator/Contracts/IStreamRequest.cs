namespace Transitio.Mediator;
 
/// <summary>
/// Marker for a request that produces a <em>sequence</em> of <typeparamref name="TResponse"/> values, consumed
/// with <c>await foreach</c> over <see cref="ISender.CreateStream{TResponse}"/>. Exactly one
/// <see cref="IStreamRequestHandler{TRequest,TResponse}"/> handles it.
/// </summary>
/// <typeparam name="TResponse">The type of each item in the stream.</typeparam>
public interface IStreamRequest<out TResponse>
{
}
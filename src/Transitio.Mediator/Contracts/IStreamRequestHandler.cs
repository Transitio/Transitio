using System.Runtime.CompilerServices;
 
namespace Transitio.Mediator;
 
/// <summary>
/// Handles a stream request by producing its items. Implement it as an <c>async</c> iterator and mark the token
/// parameter <c>[EnumeratorCancellation]</c> so a token supplied through <c>WithCancellation(...)</c> reaches it too:
/// <code>
/// public async IAsyncEnumerable&lt;OrderDto&gt; Handle(GetOrders request, [EnumeratorCancellation] CancellationToken ct)
/// {
///     await foreach (var order in repository.StreamAsync(request.Year, ct))
///         yield return order.ToDto();
/// }
/// </code>
/// </summary>
public interface IStreamRequestHandler<in TRequest, TResponse>
    where TRequest : IStreamRequest<TResponse>
{
    /// <summary>Produces the items of the stream.</summary>
    IAsyncEnumerable<TResponse> Handle(TRequest request, CancellationToken cancellationToken);
}
namespace Transitio.Mediator;
 
/// <summary>
/// Runs after the request handler returned, with the handler's response, and before the enclosing
/// <see cref="IPipelineBehavior{TRequest,TResponse}"/>s continue. It does not run when a behavior short-circuits
/// or when the handler (or a pre-processor) throws. Post-processors run one at a time in registration order; an
/// exception propagates and the remaining ones are skipped. A processor cannot replace the response.
/// </summary>
/// <remarks>
/// Matched by the exact request/response pair (a closed registration) or an open generic such as
/// <c>AuditPost&lt;TRequest, TResponse&gt;</c>. For a request without a response, <c>TResponse</c> is
/// <see cref="Unit"/>. Applies to <c>Send</c> only, not to notifications or streams.
/// </remarks>
public interface IRequestPostProcessor<in TRequest, in TResponse>
    where TRequest : notnull
{
    /// <summary>Processes the request and the handler's response.</summary>
    Task Process(TRequest request, TResponse response, CancellationToken cancellationToken);
}
namespace Transitio.Mediator;
 
/// <summary>
/// Runs before the request handler (and after every <see cref="IPipelineBehavior{TRequest,TResponse}"/>), for work
/// that only needs to observe the request: auditing, enrichment, publishing a "started" signal.
/// Pre-processors run one at a time in registration order; an exception stops the request.
/// A processor cannot replace the request or short-circuit; use a pipeline behavior for that.
/// </summary>
/// <remarks>
/// Matched by the exact request type (a closed registration) or an open generic such as
/// <c>AuditPre&lt;TRequest&gt;</c>; the built-in container does not resolve a processor for a base type.
/// Applies to <see cref="ISender.Send{TResponse}(IRequest{TResponse}, CancellationToken)"/> only, not to
/// notifications or streams.
/// </remarks>
public interface IRequestPreProcessor<in TRequest>
    where TRequest : notnull
{
    /// <summary>Processes the request before it reaches the handler.</summary>
    Task Process(TRequest request, CancellationToken cancellationToken);
}
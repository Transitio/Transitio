namespace Transitio.Resilience;
 
/// <summary>Placeholder result for actions that return nothing.</summary>
internal readonly struct VoidResult
{
}
 
/// <summary>One policy in a pipeline. <c>next</c> runs the rest of the pipeline (and finally the user's action).</summary>
internal abstract class ResilienceStrategy
{
    internal abstract ValueTask<T> ExecuteAsync<T>(Func<CancellationToken, ValueTask<T>> next, CancellationToken cancellationToken);
}
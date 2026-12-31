namespace Transitio.Resilience;
 
/// <summary>
/// An immutable, thread-safe chain of resilience strategies (retry, ...) that runs an action through them, outermost
/// strategy first. Build one with <see cref="ResiliencePipelineBuilder"/> or get a named one from
/// <see cref="ResiliencePipelineProvider"/>.
/// </summary>
/// <remarks>
/// The action receives a <see cref="CancellationToken"/> that it should honor; strategies such as timeouts can only cancel
/// cooperatively. The synchronous <c>Execute</c> methods run the same pipeline and block the calling thread while a strategy
/// waits (for example a retry delay). The first attempt runs on the calling thread, but an attempt that follows a wait may run
/// on a thread-pool thread, so do not rely on thread-affine state (<c>[ThreadStatic]</c>, STA/COM) inside a synchronous action
/// that can be retried.
/// </remarks>
public sealed class ResiliencePipeline
{
    private readonly ResilienceStrategy[] _strategies;
 
    internal ResiliencePipeline(ResilienceStrategy[] strategies) => _strategies = strategies;
 
    /// <summary>A pipeline with no strategies: it simply runs the action.</summary>
    public static ResiliencePipeline Empty { get; } = new(Array.Empty<ResilienceStrategy>());
 
    /// <summary>Runs <paramref name="action"/> through the pipeline and returns its result.</summary>
    public ValueTask<T> ExecuteAsync<T>(Func<CancellationToken, ValueTask<T>> action, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(action);
        return RunFaultingAsync(action, cancellationToken);
    }
 
    /// <summary>Runs <paramref name="action"/> through the pipeline.</summary>
    public ValueTask ExecuteAsync(Func<CancellationToken, ValueTask> action, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(action);
        return RunVoidAsync(action, cancellationToken);
    }
 
    // Run is not async (it avoids a state machine per strategy), so an action that throws before returning a task, with no
    // strategy in between to catch it, would escape the ExecuteAsync call. Report it through the returned task instead.
    private ValueTask<T> RunFaultingAsync<T>(Func<CancellationToken, ValueTask<T>> action, CancellationToken cancellationToken)
    {
        try
        {
            return Run(0, action, cancellationToken);
        }
        catch (Exception ex)
        {
            return ValueTask.FromException<T>(ex);
        }
    }
 
    private async ValueTask RunVoidAsync(Func<CancellationToken, ValueTask> action, CancellationToken cancellationToken)
        => await Run(0, async ct =>
        {
            await action(ct).ConfigureAwait(false);
            return default(VoidResult);
        }, cancellationToken).ConfigureAwait(false);
 
    /// <summary>Like <see cref="ExecuteAsync{T}(Func{CancellationToken, ValueTask{T}}, CancellationToken)"/> with a state argument, so the action can be a non-capturing lambda.</summary>
    public ValueTask<T> ExecuteAsync<TState, T>(TState state, Func<TState, CancellationToken, ValueTask<T>> action, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(action);
        return RunFaultingAsync(ct => action(state, ct), cancellationToken);
    }
 
    /// <summary>Synchronous <see cref="ExecuteAsync{T}(Func{CancellationToken, ValueTask{T}}, CancellationToken)"/>. Blocks while a strategy waits.</summary>
    public T Execute<T>(Func<CancellationToken, T> action, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(action);
        var pending = Run(0, ct => new ValueTask<T>(action(ct)), cancellationToken);
        return pending.IsCompletedSuccessfully ? pending.Result : pending.AsTask().GetAwaiter().GetResult();
    }
 
    /// <summary>Synchronous <see cref="ExecuteAsync(Func{CancellationToken, ValueTask}, CancellationToken)"/>. Blocks while a strategy waits.</summary>
    public void Execute(Action<CancellationToken> action, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(action);
        Execute<VoidResult>(ct =>
        {
            action(ct);
            return default;
        }, cancellationToken);
    }
 
    /// <summary>Like <see cref="Execute{T}(Func{CancellationToken, T}, CancellationToken)"/> with a state argument.</summary>
    public T Execute<TState, T>(TState state, Func<TState, CancellationToken, T> action, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(action);
        return Execute(ct => action(state, ct), cancellationToken);
    }
 
    private ValueTask<T> Run<T>(int index, Func<CancellationToken, ValueTask<T>> action, CancellationToken cancellationToken)
    {
        if (index == _strategies.Length)
        {
            return action(cancellationToken);
        }
 
        return _strategies[index].ExecuteAsync(ct => Run(index + 1, action, ct), cancellationToken);
    }
}
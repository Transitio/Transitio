using Transitio.Mediator;
 
namespace Transitio.Mediator.Tests;
 
// ---- wrapper-cache bug: one request type, two response types via IRequest<out TResponse> covariance
public sealed class DualResponseRequest : IRequest<string> { }
 
public sealed class DualResponseHandler : IRequestHandler<DualResponseRequest, string>
{
    public Task<string> Handle(DualResponseRequest request, CancellationToken cancellationToken) => Task.FromResult("ok");
}
 
// ---- partially-open behaviors (generic only in TRequest, fixed response)
public interface IPartialMarker { }
 
public sealed class MarkedStringRequest : IRequest<string>, IPartialMarker { }
public sealed class MarkedVoidRequest : IRequest, IPartialMarker { }
 
public sealed class MarkedStringHandler : IRequestHandler<MarkedStringRequest, string>
{
    public Task<string> Handle(MarkedStringRequest request, CancellationToken cancellationToken) => Task.FromResult("handled");
}
 
public sealed class MarkedVoidHandler : IRequestHandler<MarkedVoidRequest>
{
    private readonly PartialLog _log;
    public MarkedVoidHandler(PartialLog log) => _log = log;
    public Task Handle(MarkedVoidRequest request, CancellationToken cancellationToken) { _log.Entries.Add("handler"); return Task.CompletedTask; }
}
 
public sealed class PartialLog { public List<string> Entries { get; } = new(); }
 
// Generic in TRequest only; the response type is fixed. The marker constraint keeps it from applying
// to the other string-returning requests that the test assembly scan also finds.
public sealed class MarkingStringBehavior<TRequest> : IPipelineBehavior<TRequest, string>
    where TRequest : IRequest<string>, IPartialMarker
{
    public async Task<string> Handle(TRequest request, RequestHandlerDelegate<string> next, CancellationToken cancellationToken)
        => (await next().ConfigureAwait(false)) + "|marked";
}
 
public sealed class MarkingVoidBehavior<TRequest> : IPipelineBehavior<TRequest, Unit>
    where TRequest : IRequest<Unit>, IPartialMarker
{
    private readonly PartialLog _log;
    public MarkingVoidBehavior(PartialLog log) => _log = log;
    public async Task<Unit> Handle(TRequest request, RequestHandlerDelegate<Unit> next, CancellationToken cancellationToken)
    {
        _log.Entries.Add("behavior-before");
        var result = await next().ConfigureAwait(false);
        _log.Entries.Add("behavior-after");
        return result;
    }
}
 
// A fully open behavior, used only to check the helper's open-generic path; never resolved in tests.
public sealed class FullyOpenProbeBehavior<TRequest, TResponse> : IPipelineBehavior<TRequest, TResponse>
    where TRequest : IRequest<TResponse>
{
    public Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken) => next();
}
 
// Generic in one parameter that is NOT the request type (T is unused): not a shape the helper can close.
public sealed class UnusedParameterBehavior<TUnused> : IPipelineBehavior<Ping, string>
{
    public Task<string> Handle(Ping request, RequestHandlerDelegate<string> next, CancellationToken cancellationToken) => next();
}
 
// ---- parallel publishing
public sealed class ParallelPing : INotification { }
 
public sealed class Rendezvous
{
    public TaskCompletionSource A { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource B { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public List<string> Entries { get; } = new();
}
 
// Each handler announces itself, then waits for the other: completes only if both run concurrently.
public sealed class RendezvousHandlerA : INotificationHandler<ParallelPing>
{
    private readonly Rendezvous _r; public RendezvousHandlerA(Rendezvous r) => _r = r;
    public async Task Handle(ParallelPing notification, CancellationToken cancellationToken)
    {
        lock (_r.Entries) _r.Entries.Add("A");
        _r.A.TrySetResult();
        await _r.B.Task.ConfigureAwait(false);
    }
}
 
public sealed class RendezvousHandlerB : INotificationHandler<ParallelPing>
{
    private readonly Rendezvous _r; public RendezvousHandlerB(Rendezvous r) => _r = r;
    public async Task Handle(ParallelPing notification, CancellationToken cancellationToken)
    {
        lock (_r.Entries) _r.Entries.Add("B");
        _r.B.TrySetResult();
        await _r.A.Task.ConfigureAwait(false);
    }
}
 
public sealed class ParallelFailing : INotification { }
 
// Violates the handler contract by returning a null Task.
public sealed class NullTaskHandler : INotificationHandler<ParallelFailing>
{
    public Task Handle(ParallelFailing notification, CancellationToken cancellationToken) => null!;
}
 
public sealed class SyncThrowingHandler : INotificationHandler<ParallelFailing>
{
    public Task Handle(ParallelFailing notification, CancellationToken cancellationToken) => throw new InvalidOperationException("sync");
}
 
public sealed class AsyncThrowingHandler : INotificationHandler<ParallelFailing>
{
    public async Task Handle(ParallelFailing notification, CancellationToken cancellationToken)
    {
        await Task.Yield();
        throw new ArgumentException("async");
    }
}
 
public sealed class SurvivorHandler : INotificationHandler<ParallelFailing>
{
    private readonly NotificationLog _log; public SurvivorHandler(NotificationLog log) => _log = log;
    public async Task Handle(ParallelFailing notification, CancellationToken cancellationToken)
    {
        await Task.Yield();
        lock (_log.Entries) _log.Entries.Add("survivor");
    }
}
 
public sealed class WaitsForCancellation : INotification { }
 
public sealed class CancellableHandler : INotificationHandler<WaitsForCancellation>
{
    public Task Handle(WaitsForCancellation notification, CancellationToken cancellationToken)
        => Task.Delay(Timeout.Infinite, cancellationToken);
}
 
public sealed class ThrowsOnCancelHandler : INotificationHandler<WaitsForCancellation>
{
    public async Task Handle(WaitsForCancellation notification, CancellationToken cancellationToken)
    {
        try { await Task.Delay(Timeout.Infinite, cancellationToken); }
        catch (OperationCanceledException) { throw new InvalidOperationException("cleanup failed"); }
    }
}
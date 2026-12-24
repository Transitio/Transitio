using Microsoft.Extensions.DependencyInjection;
 
namespace Transitio.Mediator;
 
// Mirror of RequestHandlerWrapper for notifications: one closed wrapper per notification type,
// cached on the mediator.
internal abstract class NotificationHandlerWrapperBase
{
    public abstract Task Handle(
        object notification,
        IServiceProvider serviceProvider,
        NotificationPublishStrategy strategy,
        CancellationToken cancellationToken);
}
 
internal sealed class NotificationHandlerWrapper<TNotification> : NotificationHandlerWrapperBase
    where TNotification : INotification
{
    public override Task Handle(
        object notification,
        IServiceProvider serviceProvider,
        NotificationPublishStrategy strategy,
        CancellationToken cancellationToken)
    {
        var typed = (TNotification)notification;
        var handlers = serviceProvider.GetServices<INotificationHandler<TNotification>>().ToArray();
 
        return strategy == NotificationPublishStrategy.Parallel
            ? HandleParallel(handlers, typed, cancellationToken)
            : HandleSequentially(handlers, typed, cancellationToken);
    }
 
    // Handlers run sequentially in registration order. Every handler is invoked even if an
    // earlier one throws, so one faulty handler does not hide the rest; collected failures are
    // surfaced together as an AggregateException. Zero handlers is a no-op.
    private static async Task HandleSequentially(
        INotificationHandler<TNotification>[] handlers, TNotification notification, CancellationToken cancellationToken)
    {
        List<Exception>? failures = null;
        foreach (var handler in handlers)
        {
            try
            {
                await handler.Handle(notification, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                (failures ??= new List<Exception>()).Add(ex);
            }
        }
 
        ThrowIfAny(failures);
    }
 
    // Every handler is started before any is awaited. A handler that throws synchronously, or whose
    // task faults or is canceled, is recorded like any other failure so the remaining handlers are
    // unaffected and every failure is reported (Task.WhenAll alone would surface only the first).
    private static async Task HandleParallel(
        INotificationHandler<TNotification>[] handlers, TNotification notification, CancellationToken cancellationToken)
    {
        if (handlers.Length == 0)
            return;
 
        List<Exception>? failures = null;
        var running = new List<Task>(handlers.Length);
 
        foreach (var handler in handlers)
        {
            try
            {
                // A null Task breaks the handler contract; report it like the sequential path does
                // (awaiting null throws there) instead of letting WhenAll reject the whole batch.
                running.Add(handler.Handle(notification, cancellationToken)
                    ?? throw new InvalidOperationException(
                        $"Notification handler '{handler.GetType()}' returned a null Task."));
            }
            catch (Exception ex)
            {
                (failures ??= new List<Exception>()).Add(ex);
            }
        }
 
        try
        {
            await Task.WhenAll(running).ConfigureAwait(false);
        }
        catch
        {
            // Inspect every task below instead of only the first exception WhenAll rethrows.
        }
 
        foreach (var task in running)
        {
            if (task.IsFaulted)
                (failures ??= new List<Exception>()).AddRange(task.Exception!.InnerExceptions);
            else if (task.IsCanceled)
                (failures ??= new List<Exception>()).Add(new OperationCanceledException(cancellationToken));
        }
 
        ThrowIfAny(failures);
    }
 
    private static void ThrowIfAny(List<Exception>? failures)
    {
        if (failures != null)
            throw new AggregateException(
                "One or more notification handlers threw an exception.", failures);
    }
}
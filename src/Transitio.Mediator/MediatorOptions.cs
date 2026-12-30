namespace Transitio.Mediator;
 
/// <summary>How <see cref="IPublisher.Publish{TNotification}"/> runs the handlers of one notification.</summary>
public enum NotificationPublishStrategy
{
    /// <summary>
    /// One handler at a time, in registration order (the default). Every handler still runs if an
    /// earlier one throws.
    /// </summary>
    Sequential,
 
    /// <summary>
    /// Every handler is started before any is awaited, then all are awaited together. Handlers
    /// overlap wherever they await (I/O, delays); a handler's synchronous part still runs on the
    /// publishing thread. Handlers resolved from the same scope share that scope's services, so
    /// scoped dependencies that are not thread-safe (for example a DbContext) must not be used
    /// from handlers published this way.
    /// </summary>
    Parallel,
}
 
/// <summary>Settings for the mediator, supplied through <c>AddTransitioMediator(o =&gt; ...)</c>.</summary>
public sealed class MediatorOptions
{
    /// <summary>
    /// How notification handlers are run (default <see cref="NotificationPublishStrategy.Sequential"/>).
    /// With either strategy every handler runs even if another fails, and all failures are reported
    /// together in one <see cref="AggregateException"/>.
    /// </summary>
    public NotificationPublishStrategy PublishStrategy { get; set; } = NotificationPublishStrategy.Sequential;
}
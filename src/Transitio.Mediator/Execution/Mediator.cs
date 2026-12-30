using System.Collections.Concurrent;
 
namespace Transitio.Mediator;
 
/// <summary>
/// Default <see cref="IMediator"/> implementation. Resolves handlers and behaviors from the
/// container per call and caches the per-type dispatch wrappers, so it is thread-safe and can be
/// registered with any lifetime.
/// </summary>
internal sealed class Mediator : IMediator
{
    private readonly IServiceProvider _serviceProvider;
    private readonly NotificationPublishStrategy _publishStrategy;
 
    // Keyed by (request type, TResponse): the same request type can legitimately be sent with a
    // different TResponse (e.g. widened through IRequest<out TResponse> covariance), and each pair
    // needs its own closed wrapper.
    private readonly ConcurrentDictionary<(Type Request, Type Response), object> _requestWrappers = new();
    private readonly ConcurrentDictionary<Type, NotificationHandlerWrapperBase> _notificationWrappers = new();
    private readonly ConcurrentDictionary<(Type Request, Type Response), StreamHandlerWrapperBase> _streamWrappers = new();
 
    public Mediator(IServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider ?? throw new ArgumentNullException(nameof(serviceProvider));
        _publishStrategy = (serviceProvider.GetService(typeof(MediatorOptions)) as MediatorOptions)?.PublishStrategy
            ?? NotificationPublishStrategy.Sequential;
    }
 
    /// <inheritdoc />
    public Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellationToken = default)
    {
        if (request == null)
            throw new ArgumentNullException(nameof(request));
 
        var wrapper = (RequestHandlerWrapperBase<TResponse>)_requestWrappers.GetOrAdd(
            (request.GetType(), typeof(TResponse)),
            key =>
            {
                var wrapperType = typeof(RequestHandlerWrapper<,>).MakeGenericType(key.Request, key.Response);
                return Activator.CreateInstance(wrapperType)!;
            });
 
        return wrapper.Handle(request, _serviceProvider, cancellationToken);
    }
 
    /// <inheritdoc />
    public Task Send(IRequest request, CancellationToken cancellationToken = default)
        => Send<Unit>(request, cancellationToken);
 
    /// <inheritdoc />
    public IAsyncEnumerable<TResponse> CreateStream<TResponse>(IStreamRequest<TResponse> request, CancellationToken cancellationToken = default)
    {
        if (request == null)
            throw new ArgumentNullException(nameof(request));
 
        var wrapper = (StreamHandlerWrapperBase<TResponse>)GetStreamWrapper(request.GetType(), typeof(TResponse));
        return wrapper.Create(request, _serviceProvider, cancellationToken);
    }
 
    /// <inheritdoc />
    public IAsyncEnumerable<object?> CreateStream(object request, CancellationToken cancellationToken = default)
    {
        if (request == null)
            throw new ArgumentNullException(nameof(request));
 
        var requestType = request.GetType();
        var responseTypes = requestType.GetInterfaces()
            .Where(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IStreamRequest<>))
            .Select(i => i.GetGenericArguments()[0])
            .ToList();
 
        if (responseTypes.Count == 0)
            throw new ArgumentException($"'{requestType}' does not implement IStreamRequest<TResponse>.", nameof(request));
        if (responseTypes.Count > 1)
            throw new ArgumentException(
                $"'{requestType}' implements IStreamRequest<TResponse> for several response types; use CreateStream<TResponse> to choose one.",
                nameof(request));
 
        return GetStreamWrapper(requestType, responseTypes[0]).CreateBoxed(request, _serviceProvider, cancellationToken);
    }
 
    private StreamHandlerWrapperBase GetStreamWrapper(Type requestType, Type responseType)
        => _streamWrappers.GetOrAdd(
            (requestType, responseType),
            key => (StreamHandlerWrapperBase)Activator.CreateInstance(
                typeof(StreamHandlerWrapper<,>).MakeGenericType(key.Request, key.Response))!);
 
    /// <inheritdoc />
    public Task Publish<TNotification>(TNotification notification, CancellationToken cancellationToken = default)
        where TNotification : INotification
    {
        if (notification == null)
            throw new ArgumentNullException(nameof(notification));
 
        return PublishCore(notification, cancellationToken);
    }
 
    /// <inheritdoc />
    public Task Publish(object notification, CancellationToken cancellationToken = default)
    {
        if (notification == null)
            throw new ArgumentNullException(nameof(notification));
        if (notification is not INotification)
            throw new ArgumentException(
                $"'{notification.GetType()}' does not implement INotification.", nameof(notification));
 
        return PublishCore(notification, cancellationToken);
    }
 
    private Task PublishCore(object notification, CancellationToken cancellationToken)
    {
        // Key on the runtime type so a notification published via a base reference still reaches the
        // handlers registered for its concrete type.
        var wrapper = _notificationWrappers.GetOrAdd(
            notification.GetType(),
            notificationType =>
            {
                var wrapperType = typeof(NotificationHandlerWrapper<>).MakeGenericType(notificationType);
                return (NotificationHandlerWrapperBase)Activator.CreateInstance(wrapperType)!;
            });
 
        return wrapper.Handle(notification, _serviceProvider, _publishStrategy, cancellationToken);
    }
}
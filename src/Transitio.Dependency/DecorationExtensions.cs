using System;
using System.Linq;
using Microsoft.Extensions.DependencyInjection;
 
namespace Transitio.Dependency;
 
/// <summary>
/// Decorator registration for <see cref="IServiceCollection"/>: wrap an already-registered service
/// with another implementation of the same interface (caching, logging, retries...).
/// <code>
/// services.AddScoped&lt;IOrderRepository, SqlOrderRepository&gt;();
/// services.Decorate&lt;IOrderRepository, CachedOrderRepository&gt;();   // CachedOrderRepository(IOrderRepository inner, IMemoryCache cache)
/// </code>
/// </summary>
/// <remarks>
/// Every existing (unkeyed) registration of the service is wrapped, in place, so
/// <c>IEnumerable&lt;TService&gt;</c> keeps its order. The decorator takes over the original registration's
/// lifetime. The original registration moves to a private keyed service, so the container still builds
/// it, injects its dependencies and disposes it. Calling <c>Decorate</c> again wraps the previous
/// decorator, so the last call is the outermost. Call it after the service is registered.
/// Open generic services and keyed services are not supported.
/// </remarks>
public static class DecorationExtensions
{
    /// <summary>Wraps every registration of <typeparamref name="TService"/> in <typeparamref name="TDecorator"/>.</summary>
    /// <typeparam name="TService">The registered service type (not an open generic).</typeparam>
    /// <typeparam name="TDecorator">
    /// The decorator. It needs a public constructor with a <typeparamref name="TService"/> parameter (the inner
    /// instance); its other parameters are resolved from the container.
    /// </typeparam>
    public static IServiceCollection Decorate<TService, TDecorator>(this IServiceCollection services)
        where TService : class
        where TDecorator : class, TService
        => services.Decorate(typeof(TService), typeof(TDecorator));
 
    /// <summary>Non-generic form of <see cref="Decorate{TService, TDecorator}(IServiceCollection)"/>.</summary>
    public static IServiceCollection Decorate(this IServiceCollection services, Type serviceType, Type decoratorType)
    {
        if (decoratorType == null)
            throw new ArgumentNullException(nameof(decoratorType));
        ValidateService(services, serviceType);
 
        if (decoratorType.IsAbstract || decoratorType.IsInterface || decoratorType.ContainsGenericParameters)
            throw new ArgumentException($"'{decoratorType}' must be a concrete, closed type.", nameof(decoratorType));
        if (!serviceType.IsAssignableFrom(decoratorType))
            throw new ArgumentException($"'{decoratorType}' does not implement '{serviceType}'.", nameof(decoratorType));
        if (!decoratorType.GetConstructors().Any(c => c.GetParameters().Any(p => p.ParameterType.IsAssignableFrom(serviceType))))
            throw new ArgumentException(
                $"'{decoratorType}' needs a public constructor with a parameter of type '{serviceType}' to receive the decorated instance.",
                nameof(decoratorType));
 
        return services.DecorateCore(serviceType, (sp, inner) => ActivatorUtilities.CreateInstance(sp, decoratorType, inner));
    }
 
    /// <summary>
    /// Wraps every registration of <typeparamref name="TService"/> using a factory that receives the inner
    /// instance and the service provider and returns the decorated instance.
    /// </summary>
    public static IServiceCollection Decorate<TService>(
        this IServiceCollection services,
        Func<TService, IServiceProvider, TService> decorator)
        where TService : class
    {
        if (decorator == null)
            throw new ArgumentNullException(nameof(decorator));
        ValidateService(services, typeof(TService));
 
        return services.DecorateCore(typeof(TService), (sp, inner) =>
            decorator((TService)inner, sp)
            ?? throw new InvalidOperationException($"The decorator factory for '{typeof(TService)}' returned null."));
    }
 
    private static void ValidateService(IServiceCollection services, Type serviceType)
    {
        if (services == null)
            throw new ArgumentNullException(nameof(services));
        if (serviceType == null)
            throw new ArgumentNullException(nameof(serviceType));
        if (serviceType.ContainsGenericParameters)
            throw new ArgumentException($"Open generic service '{serviceType}' cannot be decorated; decorate the closed types you use.", nameof(serviceType));
    }
 
    private static IServiceCollection DecorateCore(this IServiceCollection services, Type serviceType, Func<IServiceProvider, object, object> decorate)
    {
        var indexes = Enumerable.Range(0, services.Count)
            .Where(i => services[i].ServiceType == serviceType && !services[i].IsKeyedService)
            .ToList();
 
        if (indexes.Count == 0)
        {
            var servedByOpenGeneric = serviceType.IsGenericType
                && services.Any(d => !d.IsKeyedService && d.ServiceType == serviceType.GetGenericTypeDefinition());
 
            throw new InvalidOperationException(servedByOpenGeneric
                ? $"Cannot decorate '{serviceType}': it is only served by an open generic registration, and open generic services cannot be decorated."
                : $"Cannot decorate '{serviceType}': it is not registered (or only with a key). Register the service before calling Decorate.");
        }
 
        var moved = new System.Collections.Generic.List<ServiceDescriptor>(indexes.Count);
        foreach (var index in indexes)
        {
            var original = services[index];
            var key = new object();   // unique per registration; compared by reference
 
            moved.Add(ToKeyed(original, key));
            services[index] = new ServiceDescriptor(
                serviceType,
                sp => decorate(sp, sp.GetRequiredKeyedService(serviceType, key)),
                original.Lifetime);
        }
 
        foreach (var descriptor in moved)
            services.Add(descriptor);
 
        return services;
    }
 
    private static ServiceDescriptor ToKeyed(ServiceDescriptor d, object key)
    {
        if (d.ImplementationInstance is not null)
            return new ServiceDescriptor(d.ServiceType, key, d.ImplementationInstance);
        if (d.ImplementationFactory is not null)
        {
            var factory = d.ImplementationFactory;
            return new ServiceDescriptor(d.ServiceType, key, (sp, _) => factory(sp), d.Lifetime);
        }
        return new ServiceDescriptor(d.ServiceType, key, d.ImplementationType!, d.Lifetime);
    }
}
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
 
namespace Transitio.Resilience;
 
/// <summary>Registers resilience pipelines with dependency injection.</summary>
public static class ResilienceServiceCollectionExtensions
{
    /// <summary>
    /// Registers <see cref="ResiliencePipelineProvider"/> and returns a builder for adding named pipelines. Safe to call more than once.
    /// If a <see cref="TimeProvider"/> is registered, pipelines use it for all delays.
    /// </summary>
    public static ResilienceBuilder AddTransitioResilience(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
 
        var existing = services.FirstOrDefault(d => d.ServiceType == typeof(ResilienceRegistrations))?.ImplementationInstance as ResilienceRegistrations;
        if (existing is null)
        {
            existing = new ResilienceRegistrations();
            services.AddSingleton(existing);
        }
 
        services.TryAddSingleton(sp => new ResiliencePipelineProvider(sp.GetRequiredService<ResilienceRegistrations>(), sp));
        return new ResilienceBuilder(services, existing);
    }
}
 
/// <summary>Adds named pipelines. Returned by <see cref="ResilienceServiceCollectionExtensions.AddTransitioResilience"/>.</summary>
public sealed class ResilienceBuilder
{
    private readonly ResilienceRegistrations _registrations;
 
    internal ResilienceBuilder(IServiceCollection services, ResilienceRegistrations registrations)
    {
        Services = services;
        _registrations = registrations;
    }
 
    /// <summary>The service collection being configured.</summary>
    public IServiceCollection Services { get; }
 
    /// <summary>Registers a pipeline under <paramref name="name"/>. The pipeline is built on first use and shared afterwards.</summary>
    /// <exception cref="InvalidOperationException">A pipeline with that name is already registered.</exception>
    public ResilienceBuilder AddPipeline(string name, Action<ResiliencePipelineBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        return AddPipeline(name, (builder, _) => configure(builder));
    }
 
    /// <summary>Like <see cref="AddPipeline(string, Action{ResiliencePipelineBuilder})"/>, with access to the service provider (for options or loggers).</summary>
    public ResilienceBuilder AddPipeline(string name, Action<ResiliencePipelineBuilder, IServiceProvider> configure)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(configure);
        _registrations.Add(name, configure);
        return this;
    }
}
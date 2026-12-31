using System.Collections.Concurrent;
 
namespace Transitio.Resilience;
 
/// <summary>Resolves the named pipelines registered with <c>AddTransitioResilience().AddPipeline(...)</c>.</summary>
public sealed class ResiliencePipelineProvider
{
    private readonly ResilienceRegistrations _registrations;
    private readonly IServiceProvider _services;
    private readonly ConcurrentDictionary<string, Lazy<ResiliencePipeline>> _pipelines = new(StringComparer.Ordinal);
 
    internal ResiliencePipelineProvider(ResilienceRegistrations registrations, IServiceProvider services)
    {
        _registrations = registrations;
        _services = services;
    }
 
    /// <summary>
    /// Returns the pipeline registered under <paramref name="name"/>. The same instance is returned every time, so state such as
    /// a circuit breaker is shared by all callers.
    /// </summary>
    /// <exception cref="InvalidOperationException">No pipeline is registered under that name.</exception>
    public ResiliencePipeline GetPipeline(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (!_registrations.TryGet(name, out var configure))
        {
            throw new InvalidOperationException($"No resilience pipeline is registered under the name '{name}'. Register it with AddTransitioResilience().AddPipeline(\"{name}\", ...).");
        }
 
        var lazy = _pipelines.GetOrAdd(name, _ => new Lazy<ResiliencePipeline>(() =>
        {
            var builder = new ResiliencePipelineBuilder
            {
                TimeProvider = (TimeProvider?)_services.GetService(typeof(TimeProvider)) ?? TimeProvider.System,
            };
            configure(builder, _services);
            return builder.Build();
        }));
 
        try
        {
            return lazy.Value;
        }
        catch
        {
            // Do not cache a failed build (for example a service that was not ready yet): the next call builds again.
            _pipelines.TryRemove(new KeyValuePair<string, Lazy<ResiliencePipeline>>(name, lazy));
            throw;
        }
    }
}
 
internal sealed class ResilienceRegistrations
{
    private readonly Dictionary<string, Action<ResiliencePipelineBuilder, IServiceProvider>> _configure = new(StringComparer.Ordinal);
 
    internal void Add(string name, Action<ResiliencePipelineBuilder, IServiceProvider> configure)
    {
        lock (_configure)
        {
            if (!_configure.TryAdd(name, configure))
            {
                throw new InvalidOperationException($"A resilience pipeline named '{name}' is already registered.");
            }
        }
    }
 
    internal bool TryGet(string name, out Action<ResiliencePipelineBuilder, IServiceProvider> configure)
    {
        lock (_configure)
        {
            return _configure.TryGetValue(name, out configure!);
        }
    }
}
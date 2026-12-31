using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
 
namespace Transitio.Resilience.Tests;
 
public class DependencyInjectionTests
{
    [Fact]
    public void Named_pipelines_are_singletons_built_once()
    {
        var services = new ServiceCollection();
        var builds = 0;
        services.AddTransitioResilience().AddPipeline("a", b => { builds++; b.AddRetry(); });
        using var provider = services.BuildServiceProvider();
        var pipelines = provider.GetRequiredService<ResiliencePipelineProvider>();
 
        Assert.Same(pipelines.GetPipeline("a"), pipelines.GetPipeline("a"));
        Assert.Same(pipelines, provider.GetRequiredService<ResiliencePipelineProvider>());
        Assert.Equal(1, builds);
    }
 
    [Fact]
    public void Different_names_give_different_pipelines()
    {
        var services = new ServiceCollection();
        services.AddTransitioResilience().AddPipeline("a", b => b.AddRetry()).AddPipeline("b", b => b.AddRetry());
        using var provider = services.BuildServiceProvider();
        var pipelines = provider.GetRequiredService<ResiliencePipelineProvider>();
 
        Assert.NotSame(pipelines.GetPipeline("a"), pipelines.GetPipeline("b"));
    }
 
    [Fact]
    public void An_unknown_name_throws_and_names_it()
    {
        var services = new ServiceCollection();
        services.AddTransitioResilience();
        using var provider = services.BuildServiceProvider();
 
        var ex = Assert.Throws<InvalidOperationException>(() => provider.GetRequiredService<ResiliencePipelineProvider>().GetPipeline("missing"));
 
        Assert.Contains("'missing'", ex.Message);
    }
 
    [Fact]
    public void A_duplicate_name_is_rejected_and_names_it()
    {
        var builder = new ServiceCollection().AddTransitioResilience().AddPipeline("a", b => { });
 
        var ex = Assert.Throws<InvalidOperationException>(() => builder.AddPipeline("a", b => { }));
 
        Assert.Contains("'a'", ex.Message);
    }
 
    [Fact]
    public void Calling_AddTransitioResilience_twice_keeps_earlier_registrations()
    {
        var services = new ServiceCollection();
        services.AddTransitioResilience().AddPipeline("a", b => b.AddRetry());
        services.AddTransitioResilience().AddPipeline("b", b => b.AddRetry());
        using var provider = services.BuildServiceProvider();
        var pipelines = provider.GetRequiredService<ResiliencePipelineProvider>();
 
        Assert.NotNull(pipelines.GetPipeline("a"));
        Assert.NotNull(pipelines.GetPipeline("b"));
    }
 
    [Fact]
    public async Task A_registered_TimeProvider_drives_the_delays_and_the_service_provider_is_passed_to_configure()
    {
        var time = new FakeTimeProvider();
        var services = new ServiceCollection();
        services.AddSingleton<TimeProvider>(time);
        services.AddSingleton(new RetrySettings(2));
        services.AddTransitioResilience().AddPipeline("a", (b, sp) =>
            b.AddRetry(o => { o.MaxRetryAttempts = sp.GetRequiredService<RetrySettings>().Retries; o.Delay = TimeSpan.FromHours(1); }));
        using var provider = services.BuildServiceProvider();
        var pipeline = provider.GetRequiredService<ResiliencePipelineProvider>().GetPipeline("a");
        var calls = 0;
 
        var pending = pipeline.ExecuteAsync(ct => { calls++; return calls < 3 ? throw new InvalidOperationException() : new ValueTask<int>(calls); });
        Assert.Equal(1, calls);
        Assert.Equal(3, await TestSupport.DriveAsync(time, pending));     // MaxRetryAttempts = 2 came from the service provider; no real waiting happened
    }
 
    [Fact]
    public void A_failed_build_is_not_cached_so_a_later_call_can_succeed()
    {
        var services = new ServiceCollection();
        var attempts = 0;
        services.AddTransitioResilience().AddPipeline("flaky-config", b =>
        {
            if (++attempts == 1)
            {
                throw new InvalidOperationException("dependency not ready");
            }
 
            b.AddRetry();
        });
        using var provider = services.BuildServiceProvider();
        var pipelines = provider.GetRequiredService<ResiliencePipelineProvider>();
 
        Assert.Throws<InvalidOperationException>(() => pipelines.GetPipeline("flaky-config"));
        var pipeline = pipelines.GetPipeline("flaky-config");
 
        Assert.NotNull(pipeline);
        Assert.Same(pipeline, pipelines.GetPipeline("flaky-config"));
        Assert.Equal(2, attempts);
    }
 
    [Fact]
    public void Argument_checks()
    {
        Assert.Throws<ArgumentNullException>(() => ((IServiceCollection)null!).AddTransitioResilience());
        var builder = new ServiceCollection().AddTransitioResilience();
        Assert.Throws<ArgumentException>(() => builder.AddPipeline(" ", b => { }));
        Assert.Throws<ArgumentNullException>(() => builder.AddPipeline("x", (Action<ResiliencePipelineBuilder>)null!));
    }
 
    private sealed record RetrySettings(int Retries);
}
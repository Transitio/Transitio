using Microsoft.Extensions.DependencyInjection;
using Transitio.Dependency;
using Xunit;
 
namespace Transitio.Dependency.Tests;
 
public class DecorateTests
{
    public interface IGreeter { string Greet(string name); }
    public class PlainGreeter : IGreeter { public string Greet(string name) => $"Hello {name}"; }
    public class Shouting : IGreeter
    {
        private readonly IGreeter _inner;
        public Shouting(IGreeter inner) { _inner = inner; }
        public string Greet(string name) => _inner.Greet(name).ToUpperInvariant();
    }
    public class Bracketed : IGreeter
    {
        private readonly IGreeter _inner;
        private readonly Marker _marker;
        public Bracketed(Marker marker, IGreeter inner) { _inner = inner; _marker = marker; }
        public string Greet(string name) => $"{_marker.Text}{_inner.Greet(name)}{_marker.Text}";
    }
    public class Marker { public string Text { get; set; } = "|"; }
    public class NoInnerCtor : IGreeter { public string Greet(string name) => name; }
    public abstract class AbstractGreeter : IGreeter { public abstract string Greet(string name); }
 
    public class DisposableGreeter : IGreeter, IDisposable
    {
        public static int Disposed;
        public string Greet(string name) => name;
        public void Dispose() => Disposed++;
    }
    public class DisposableDecorator : IGreeter, IDisposable
    {
        public static int Disposed;
        private readonly IGreeter _inner;
        public DisposableDecorator(IGreeter inner) { _inner = inner; }
        public string Greet(string name) => _inner.Greet(name);
        public void Dispose() => Disposed++;
    }
 
    public class NeedsDeps : IGreeter
    {
        public Marker Marker { get; }
        public NeedsDeps(Marker marker) { Marker = marker; }
        public string Greet(string name) => Marker.Text + name;
    }
 
    [Fact]
    public void Wraps_the_registered_service()
    {
        var sp = new ServiceCollection().AddTransient<IGreeter, PlainGreeter>().Decorate<IGreeter, Shouting>().BuildServiceProvider();
        Assert.Equal("HELLO ADA", sp.GetRequiredService<IGreeter>().Greet("Ada"));
    }
 
    [Fact]
    public void Decorator_dependencies_come_from_the_container_and_inner_is_injected_explicitly()
    {
        var sp = new ServiceCollection()
            .AddSingleton(new Marker { Text = "*" })
            .AddTransient<IGreeter, PlainGreeter>()
            .Decorate<IGreeter, Bracketed>()
            .BuildServiceProvider();
        Assert.Equal("*Hello Ada*", sp.GetRequiredService<IGreeter>().Greet("Ada"));
    }
 
    [Fact]
    public void Inner_gets_its_own_constructor_dependencies()
    {
        var sp = new ServiceCollection()
            .AddSingleton(new Marker { Text = "#" })
            .AddTransient<IGreeter, NeedsDeps>()
            .Decorate<IGreeter, Shouting>()
            .BuildServiceProvider();
        Assert.Equal("#ADA", sp.GetRequiredService<IGreeter>().Greet("ada"));
    }
 
    [Fact]
    public void Chained_decorators_last_call_is_outermost()
    {
        var sp = new ServiceCollection()
            .AddSingleton(new Marker { Text = "-" })
            .AddTransient<IGreeter, PlainGreeter>()
            .Decorate<IGreeter, Shouting>()
            .Decorate<IGreeter, Bracketed>()
            .BuildServiceProvider();
        Assert.Equal("-HELLO ADA-", sp.GetRequiredService<IGreeter>().Greet("Ada"));
    }
 
    [Fact]
    public void Singleton_lifetime_is_preserved()
    {
        var sp = new ServiceCollection().AddSingleton<IGreeter, PlainGreeter>().Decorate<IGreeter, Shouting>().BuildServiceProvider();
        Assert.Same(sp.GetRequiredService<IGreeter>(), sp.GetRequiredService<IGreeter>());
    }
 
    [Fact]
    public void Transient_lifetime_is_preserved()
    {
        var sp = new ServiceCollection().AddTransient<IGreeter, PlainGreeter>().Decorate<IGreeter, Shouting>().BuildServiceProvider();
        Assert.NotSame(sp.GetRequiredService<IGreeter>(), sp.GetRequiredService<IGreeter>());
    }
 
    [Fact]
    public void Scoped_lifetime_is_preserved()
    {
        var sp = new ServiceCollection().AddScoped<IGreeter, PlainGreeter>().Decorate<IGreeter, Shouting>().BuildServiceProvider();
        using var a = sp.CreateScope();
        using var b = sp.CreateScope();
        Assert.Same(a.ServiceProvider.GetRequiredService<IGreeter>(), a.ServiceProvider.GetRequiredService<IGreeter>());
        Assert.NotSame(a.ServiceProvider.GetRequiredService<IGreeter>(), b.ServiceProvider.GetRequiredService<IGreeter>());
    }
 
    [Fact]
    public void Every_registration_is_wrapped_and_order_is_kept()
    {
        var services = new ServiceCollection();
        services.AddTransient<IGreeter, PlainGreeter>();
        services.AddTransient<IGreeter>(_ => new FuncGreeter("two"));
        services.AddSingleton<IGreeter>(new FuncGreeter("three"));
        services.Decorate<IGreeter, Shouting>();
 
        var all = services.BuildServiceProvider().GetServices<IGreeter>().Select(g => g.Greet("x")).ToList();
        Assert.Equal(new[] { "HELLO X", "TWO", "THREE" }, all);
    }
 
    private sealed class FuncGreeter : IGreeter
    {
        private readonly string _text;
        public FuncGreeter(string text) { _text = text; }
        public string Greet(string name) => _text;
    }
 
    [Fact]
    public void Factory_registrations_and_instances_are_supported()
    {
        var sp = new ServiceCollection()
            .AddTransient<IGreeter>(_ => new FuncGreeter("made by factory"))
            .Decorate<IGreeter, Shouting>()
            .BuildServiceProvider();
        Assert.Equal("MADE BY FACTORY", sp.GetRequiredService<IGreeter>().Greet("x"));
    }
 
    [Fact]
    public void Factory_registration_keeps_its_lifetime_for_the_inner_instance()
    {
        var created = 0;
        var sp = new ServiceCollection()
            .AddTransient<IGreeter>(_ => { created++; return new FuncGreeter("f"); })
            .Decorate<IGreeter, Shouting>()
            .BuildServiceProvider();
        sp.GetRequiredService<IGreeter>();
        sp.GetRequiredService<IGreeter>();
        Assert.Equal(2, created);
    }
 
    public class TakesGreeterButIsNotOne { public TakesGreeterButIsNotOne(IGreeter inner) { } }
 
    [Fact]
    public void Decorator_must_implement_the_service()
    {
        var services = new ServiceCollection().AddTransient<IGreeter, PlainGreeter>();
        Assert.Throws<ArgumentException>(() => services.Decorate(typeof(IGreeter), typeof(TakesGreeterButIsNotOne)));
    }
 
    [Fact]
    public void Factory_decorator_overload_receives_inner_and_provider()
    {
        var sp = new ServiceCollection()
            .AddSingleton(new Marker { Text = "!" })
            .AddTransient<IGreeter, PlainGreeter>()
            .Decorate<IGreeter>((inner, p) => new FuncGreeter(inner.Greet("z") + p.GetRequiredService<Marker>().Text))
            .BuildServiceProvider();
        Assert.Equal("Hello z!", sp.GetRequiredService<IGreeter>().Greet("ignored"));
    }
 
    [Fact]
    public void Container_disposes_both_inner_and_decorator()
    {
        DisposableGreeter.Disposed = 0;
        DisposableDecorator.Disposed = 0;
        var sp = new ServiceCollection().AddScoped<IGreeter, DisposableGreeter>().Decorate<IGreeter, DisposableDecorator>().BuildServiceProvider();
        using (var scope = sp.CreateScope())
            scope.ServiceProvider.GetRequiredService<IGreeter>();
 
        Assert.Equal(1, DisposableGreeter.Disposed);
        Assert.Equal(1, DisposableDecorator.Disposed);
    }
 
    [Fact]
    public void Keyed_registrations_of_the_same_service_are_left_alone()
    {
        var services = new ServiceCollection();
        services.AddKeyedTransient<IGreeter, PlainGreeter>("k");
        services.AddTransient<IGreeter, PlainGreeter>();
        services.Decorate<IGreeter, Shouting>();
        var sp = services.BuildServiceProvider();
        Assert.Equal("Hello x", sp.GetRequiredKeyedService<IGreeter>("k").Greet("x"));
        Assert.Equal("HELLO X", sp.GetRequiredService<IGreeter>().Greet("x"));
    }
 
    [Fact]
    public void Guards()
    {
        var services = new ServiceCollection();
        Assert.Throws<InvalidOperationException>(() => services.Decorate<IGreeter, Shouting>());               // not registered
        services.AddKeyedTransient<IGreeter, PlainGreeter>("k");
        Assert.Throws<InvalidOperationException>(() => services.Decorate<IGreeter, Shouting>());               // keyed only
        services.AddTransient<IGreeter, PlainGreeter>();
        Assert.Throws<ArgumentException>(() => services.Decorate<IGreeter, NoInnerCtor>());                    // no inner parameter
        Assert.Throws<ArgumentException>(() => services.Decorate(typeof(IGreeter), typeof(AbstractGreeter)));
        Assert.Throws<ArgumentException>(() => services.Decorate(typeof(IGreeter), typeof(string)));
        Assert.Throws<ArgumentException>(() => services.Decorate(typeof(IEnumerable<>), typeof(List<>)));
        Assert.Throws<ArgumentNullException>(() => services.Decorate<IGreeter>(null!));
        Assert.Throws<ArgumentNullException>(() => ((IServiceCollection)null!).Decorate<IGreeter, Shouting>());
        Assert.Equal(2, services.Count);   // failed calls changed nothing
    }
 
    [Fact]
    public void Null_from_factory_decorator_is_reported()
    {
        var sp = new ServiceCollection().AddTransient<IGreeter, PlainGreeter>().Decorate<IGreeter>((_, _) => null!).BuildServiceProvider();
        Assert.Throws<InvalidOperationException>(() => sp.GetRequiredService<IGreeter>());
    }
}
 
public class DecorateContainerModeTests
{
    public interface IRepo<T> { string Name { get; } }
    public class Repo<T> : IRepo<T> { public string Name => "repo"; }
    public class LoggingRepo<T> : IRepo<T>
    {
        private readonly IRepo<T> _inner;
        public LoggingRepo(IRepo<T> inner) { _inner = inner; }
        public string Name => "log:" + _inner.Name;
    }
 
    public interface IClock { string Now { get; } }
    public class Clock : IClock { public string Now => "now"; }
    public class FrozenClock : IClock
    {
        private readonly IClock _inner;
        public FrozenClock(IClock inner) { _inner = inner; }
        public string Now => "frozen:" + _inner.Now;
    }
 
    [Fact]
    public void Works_with_ValidateScopes_and_ValidateOnBuild()
    {
        var services = new ServiceCollection().AddScoped<IClock, Clock>().AddSingleton<Clock>();
        services.Decorate<IClock, FrozenClock>();
        var sp = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
 
        using var scope = sp.CreateScope();
        Assert.Equal("frozen:now", scope.ServiceProvider.GetRequiredService<IClock>().Now);
        Assert.Throws<InvalidOperationException>(() => sp.GetRequiredService<IClock>());   // still scoped
    }
 
    [Fact]
    public void Closed_type_served_by_an_open_generic_registration_gets_a_helpful_error()
    {
        var services = new ServiceCollection().AddTransient(typeof(IRepo<>), typeof(Repo<>));
        var ex = Assert.Throws<InvalidOperationException>(() => services.Decorate<IRepo<int>, LoggingRepo<int>>());
        Assert.Contains("open generic", ex.Message);
    }
}
 
public class DecorateMapperIntegrationTests
{
    public class CountingMapper : Transitio.Mapper.IMapper
    {
        public static int Calls;
        private readonly Transitio.Mapper.IMapper _inner;
        public CountingMapper(Transitio.Mapper.IMapper inner) { _inner = inner; }
        public TDestination Map<TDestination>(object source) { Calls++; return _inner.Map<TDestination>(source); }
    }
 
    [Fact]
    public void Decorating_the_Transitio_mapper_keeps_mapping_working_and_TryAdd_idempotent()
    {
        CountingMapper.Calls = 0;
        var services = new ServiceCollection();
        services.AddTransitio(cfg => cfg.CreateMap<User, UserDto>());
        services.Decorate<Transitio.Mapper.IMapper, CountingMapper>();
        services.TryAddTransitio(cfg => cfg.CreateMap<User, UserDto>());   // must still be a no-op
        services.AddKeyedTransitio("other", cfg => cfg.CreateMap<User, UserDto>());
 
        var sp = services.BuildServiceProvider();
        var dto = sp.GetRequiredService<Transitio.Mapper.IMapper>().Map<UserDto>(new User { Name = "Ada", Age = 36 });
 
        Assert.Equal("Ada", dto.Name);
        Assert.Equal(1, CountingMapper.Calls);
        Assert.IsNotType<CountingMapper>(sp.GetRequiredKeyedService<Transitio.Mapper.IMapper>("other"));
    }
 
    [Fact]
    public async Task Concurrent_resolution_of_a_decorated_singleton_yields_one_instance()
    {
        var services = new ServiceCollection().AddSingleton<DecorateTests.IGreeter, DecorateTests.PlainGreeter>();
        services.Decorate<DecorateTests.IGreeter, DecorateTests.Shouting>();
        var sp = services.BuildServiceProvider();
        var all = await Task.WhenAll(Enumerable.Range(0, 100).Select(_ => Task.Run(() => sp.GetRequiredService<DecorateTests.IGreeter>())));
        Assert.Single(all.Distinct());
    }
}
#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Threading;
 
namespace Transitio.Mapper;
 
// Constructor-based mapping: building destinations that have no parameterless constructor (positional
// records, immutable classes) or that are created by ConstructUsing. See docs/mapping-features.md.
public partial class MappingExpression<TSource, TDestination> : IConstructingMapping
{
    private static readonly IReadOnlySet<string> NoMembers = new HashSet<string>();
 
    private ConstructorPlan? _plan;
    private bool? _usesConstructor;
 
    /// <summary>
    /// Creates the destination with <paramref name="factory"/> instead of a constructor chosen by the mapper.
    /// The members of the instance it returns are then mapped as usual (nothing is treated as bound), so the
    /// factory only needs to satisfy construction. Useful for types the automatic rules cannot build and for
    /// choosing between equally good constructors. <c>BeforeMap</c> runs after the factory.
    /// </summary>
    public MappingExpression<TSource, TDestination> ConstructUsing(Func<TSource, TDestination> factory)
    {
        if (factory == null) throw new ArgumentNullException(nameof(factory));
        return ConstructUsing((s, _) => factory(s));
    }
 
    /// <summary><see cref="ConstructUsing(Func{TSource, TDestination})"/> with access to the mapping context.</summary>
    public MappingExpression<TSource, TDestination> ConstructUsing(Func<TSource, IMappingContext, TDestination> factory)
    {
        if (factory == null) throw new ArgumentNullException(nameof(factory));
        if (typeof(TDestination).IsValueType)
            throw new InvalidOperationException(
                $"ConstructUsing is not supported for the value type {typeof(TDestination).Name}: structs are created with their default value, " +
                "and members cannot be mapped onto a boxed copy. Map the members with ForMember instead.");
 
        _typeMap.ConstructUsing = (s, ctx) => (object?)factory((TSource)s, ctx)
            ?? throw new InvalidOperationException($"The ConstructUsing factory for {typeof(TSource).Name} -> {typeof(TDestination).Name} returned null.");
        _plan = null;
        _usesConstructor = null;
        return this;
    }
 
    /// <summary>
    /// Configures a constructor parameter by name (case-insensitive) with the same options as
    /// <c>ForMember</c>: <c>MapFrom</c>, <c>Ignore</c>, <c>Condition</c>, <c>NullSubstitute</c>. Use it for a
    /// parameter that is not also a destination member; for one that is, <c>ForMember</c> already applies.
    /// An entry here wins over a <c>ForMember</c> for the same name.
    /// </summary>
    public MappingExpression<TSource, TDestination> ForCtorParam(string parameterName, Action<MemberOptions<TSource>> config)
    {
        if (string.IsNullOrWhiteSpace(parameterName)) throw new ArgumentException("A parameter name is required.", nameof(parameterName));
        if (config == null) throw new ArgumentNullException(nameof(config));
 
        if (!NeedsConstructorPlan())
            throw new InvalidOperationException(
                $"ForCtorParam has no effect: {typeof(TDestination).Name} has a parameterless constructor, so it is created without constructor " +
                "arguments. Configure the property with ForMember, or use ConstructUsing(...) to build it through a constructor.");
 
        var constructors = typeof(TDestination).GetConstructors();
        var parameter = constructors
            .SelectMany(c => c.GetParameters())
            .FirstOrDefault(p => string.Equals(p.Name, parameterName, StringComparison.OrdinalIgnoreCase));
 
        if (parameter == null)
        {
            var known = constructors.SelectMany(c => c.GetParameters()).Select(p => p.Name).Distinct().ToList();
            throw new InvalidOperationException(
                $"'{typeof(TDestination).Name}' has no public constructor parameter named '{parameterName}'" +
                (known.Count > 0 ? $" (parameters: {string.Join(", ", known)})." : " (it has no public constructor with parameters)."));
        }
 
        if (!_typeMap.ConstructorParamMaps.TryGetValue(parameterName, out var propertyMap))
        {
            propertyMap = new PropertyMap { DestinationProperty = parameter.Name! };
            _typeMap.ConstructorParamMaps[parameterName] = propertyMap;
        }
 
        config(new MemberOptions<TSource>(propertyMap));
 
        if (propertyMap.NullSubstitute != null)
            ValidateNullSubstitute(parameter.Name!, parameter.ParameterType, propertyMap.NullSubstitute);
 
        _plan = null;
        return this;
    }
 
    // ---- IConstructingMapping
 
    bool IConstructingMapping.UsesConstructor => UsesConstructor;
 
    private bool UsesConstructor
        => _usesConstructor ??= _customFunc == null && (_typeMap.ConstructUsing != null || NeedsConstructorPlan());   // Using(...) replaces the whole mapping
 
    // Constructor mapping replaces `new TDestination()` only where that cannot work: a concrete reference type
    // without a parameterless constructor. (Value types always have one; abstract types and
    // interfaces keep failing exactly as before.)
    private static bool NeedsConstructorPlan()
    {
        var type = typeof(TDestination);
        // A non-public parameterless constructor counts: the compiled `new T()` path has always accepted it.
        return !type.IsValueType && !type.IsAbstract && !type.IsInterface
               && type.GetConstructor(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, Type.EmptyTypes, null) == null;
    }
 
    IReadOnlySet<string> IConstructingMapping.BoundMembers
        => _typeMap.ConstructUsing != null ? NoMembers : GetPlan().BoundMembers;
 
    object IConstructingMapping.Construct(object source, MappingContext context) => Construct(source, context);
 
    void IConstructingMapping.MapRemaining(object source, object destination, MappingContext context)
    {
        var bound = _typeMap.ConstructUsing != null ? null : GetPlan().BoundMembers;
        MapInto((TSource)source, (TDestination)destination, context, bound);
    }
 
    IReadOnlySet<string> IConstructingMapping.Validate(List<string> errors)
    {
        if (_typeMap.ConstructUsing != null)
            return NoMembers;
 
        var plan = BuildPlan(errors);
        return plan?.BoundMembers ?? NoMembers;
    }
 
    private ConstructorPlan GetPlan()
        => _plan ?? LazyInitializer.EnsureInitialized(ref _plan, () => BuildPlan(null)!)!;
 
    private object Construct(object source, MappingContext context)
    {
        if (_typeMap.ConstructUsing is { } factory)
            return factory(source, context);
 
        var plan = GetPlan();
 
        // The destination does not exist yet while its constructor arguments are mapped, so a graph that
        // loops back through constructor parameters can never be completed: stop it with a clear error
        // instead of recursing until the stack overflows.
        context.Constructing ??= new HashSet<(object, Type)>(ConstructingKeyComparer.Instance);
        var key = (source, typeof(TDestination));
        if (!context.Constructing.Add(key))
        {
            throw new InvalidOperationException(
                $"Cannot map {typeof(TSource).Name} -> {typeof(TDestination).Name}: the object graph loops back through " +
                "a constructor parameter, so the destination cannot be built. Make one side of the loop a settable " +
                "property, or use ConstructUsing and set the back-reference in AfterMap.");
        }
 
        try
        {
            var arguments = new object?[plan.Arguments.Length];
            for (var i = 0; i < arguments.Length; i++)
                arguments[i] = plan.Arguments[i](source, context);
 
            return plan.Invoke(arguments);
        }
        finally
        {
            context.Constructing.Remove(key);
        }
    }
 
    // ---- plan building
 
    // Chooses the constructor and builds its argument resolvers. With errors == null a problem throws an
    // InvalidOperationException (the first Map); with a list it is recorded and null is returned (validation).
    private ConstructorPlan? BuildPlan(List<string>? errors)
    {
        var destType = typeof(TDestination);
        var sourceType = typeof(TSource);
        var constructors = destType.GetConstructors();
 
        if (constructors.Length == 0)
            return Fail(errors, $"Cannot construct {destType.Name}: it has no public constructor. Use ConstructUsing(...).");
 
        var candidates = constructors
            .Select(c => (Constructor: c, Bindings: c.GetParameters().Select(BindParameter).ToArray()))
            .ToList();
 
        var usable = candidates.Where(c => c.Bindings.All(b => b.Problem == null)).ToList();
 
        if (usable.Count == 0)
        {
            // Report against the closest candidate: the one with the most satisfied parameters (then the most parameters).
            var closest = candidates
                .OrderByDescending(c => c.Bindings.Count(b => b.Problem == null))
                .ThenByDescending(c => c.Bindings.Length)
                .First();
 
            var problems = closest.Bindings.Where(b => b.Problem != null).Select(b => b.Problem);
            return Fail(errors,
                $"Cannot construct {destType.Name} from {sourceType.Name} with constructor ({Describe(closest.Constructor)}): " +
                string.Join("; ", problems) +
                ". Configure the parameter with ForCtorParam/ForMember, add a matching source member, or use ConstructUsing(...).");
        }
 
        var most = usable.Max(c => c.Bindings.Length);
        var best = usable.Where(c => c.Bindings.Length == most).ToList();
 
        if (best.Count > 1)
        {
            return Fail(errors,
                $"Constructor selection for {destType.Name} is ambiguous: " +
                string.Join(" and ", best.Select(c => $"({Describe(c.Constructor)})")) +
                $" can all be satisfied from {sourceType.Name}. Use ConstructUsing(...) to pick one.");
        }
 
        var chosen = best[0];
        var bound = new HashSet<string>();
        foreach (var binding in chosen.Bindings)
        {
            if (binding.BoundMember != null)
                bound.Add(binding.BoundMember);
        }
 
        return new ConstructorPlan(
            chosen.Bindings.Select(b => b.Resolve).ToArray()!,
            bound,
            CompileInvoker(chosen.Constructor));
    }
 
    private static ConstructorPlan? Fail(List<string>? errors, string message)
    {
        if (errors == null)
            throw new InvalidOperationException(message);
 
        errors.Add(message);
        return null;
    }
 
    private static string Describe(ConstructorInfo constructor)
        => string.Join(", ", constructor.GetParameters().Select(p => $"{p.ParameterType.Name} {p.Name}"));
 
    private static Func<object?[], object> CompileInvoker(ConstructorInfo constructor)
    {
        var args = Expression.Parameter(typeof(object[]), "args");
        var parameters = constructor.GetParameters()
            .Select((p, i) => (Expression)Expression.Convert(Expression.ArrayIndex(args, Expression.Constant(i)), p.ParameterType));
 
        return Expression.Lambda<Func<object?[], object>>(
            Expression.Convert(Expression.New(constructor, parameters), typeof(object)), args).Compile();
    }
 
    private sealed class Binding
    {
        public string? Problem { get; init; }
        public string? BoundMember { get; init; }
        public Func<object, MappingContext, object?> Resolve { get; init; } = (_, _) => null;
    }
 
    // Decides how one constructor parameter is supplied (first match wins): a ForCtorParam/ForMember
    // configuration, a same-named source member (ignoring case), the flattening convention, the parameter's
    // default value. The returned resolver also applies Ignore / Condition / NullSubstitute and converts the value.
    private Binding BindParameter(ParameterInfo parameter)
    {
        var name = parameter.Name ?? $"arg{parameter.Position}";
        var paramType = parameter.ParameterType;
        var map = FindParameterMap(name);
        var boundMember = typeof(TDestination).GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase))?.Name;
 
        var ignore = map?.Ignore == true;
        var custom = map?.CustomMappingWithContext != null || map?.CustomMapping != null;
 
        Func<object, object?>? read = null;
        Type? sourceMemberType = null;
 
        if (!ignore && !custom)
        {
            var path = ResolveSourcePath(name, paramType);
            if (path != null)
            {
                read = CompileReader(path);
                sourceMemberType = path[^1].PropertyType;
            }
        }
 
        if (!ignore && !custom && read == null && !parameter.HasDefaultValue)
        {
            return new Binding
            {
                Problem = $"parameter '{name}' ({paramType.Name}) has no matching source member, ForCtorParam/ForMember, or default value"
            };
        }
 
        if (sourceMemberType != null && !IsCompatible(sourceMemberType, paramType))
        {
            return new Binding
            {
                Problem = $"source member for parameter '{name}' is {sourceMemberType.Name} but the parameter is {paramType.Name} " +
                          $"(add CreateMap<{sourceMemberType.Name}, {paramType.Name}>() or map it with ForCtorParam)"
            };
        }
 
        // A direct, unmapped value needs no conversion beyond "null becomes default(T)".
        var direct = sourceMemberType != null && IsDirect(sourceMemberType, paramType);
 
        object? Resolve(object source, MappingContext context)
        {
            if (ignore)
                return DefaultFor(parameter);
 
            if (map?.Condition != null && !map.Condition(source))
                return DefaultFor(parameter);
 
            object? value;
            if (map?.CustomMappingWithContext != null)
                value = map.CustomMappingWithContext(source, context);
            else if (map?.CustomMapping != null)
                value = map.CustomMapping(source);
            else if (read != null)
                value = read(source);
            else
                return DefaultFor(parameter); // no source member: the parameter's own default
 
            value ??= map?.NullSubstitute?.Invoke();
 
            return direct ? NullToDefault(value, paramType) : ConvertArgument(value, parameter, context, custom || read == null ? null : sourceMemberType);
        }
 
        return new Binding { BoundMember = boundMember, Resolve = Resolve };
    }
 
    // A ForCtorParam entry, else a ForMember for the same-named member (derived map first, then included base maps).
    private PropertyMap? FindParameterMap(string parameterName)
    {
        if (_typeMap.ConstructorParamMaps.TryGetValue(parameterName, out var explicitMap))
            return explicitMap;
 
        return FindMemberMap(_typeMap, parameterName, new HashSet<TypeMap>());
    }
 
    // An entry that configures nothing (for example the one ReverseMap() or an empty ForMember leaves) does not hide
    // a configuration further down. Included maps are searched last-first: a later Include overrides an earlier one.
    private PropertyMap? FindMemberMap(TypeMap typeMap, string name, HashSet<TypeMap> visited)
    {
        if (!visited.Add(typeMap))
            return null;
 
        foreach (var pair in typeMap.PropertyMaps)
        {
            if (string.Equals(pair.Key, name, StringComparison.OrdinalIgnoreCase) && HasBehavior(pair.Value))
                return pair.Value;
        }
 
        for (var i = typeMap.IncludedMaps.Count - 1; i >= 0; i--)
        {
            if (_typeMaps.TryGetValue(typeMap.IncludedMaps[i], out var baseMap) && FindMemberMap(baseMap, name, visited) is { } found)
                return found;
        }
 
        return null;
    }
 
    private static bool HasBehavior(PropertyMap map)
        => map.Ignore || map.Condition != null || map.NullSubstitute != null || map.CustomMapping != null || map.CustomMappingWithContext != null;
 
    // Same-named source property (exact, then PascalCased, then ignoring case), else the flattening convention.
    private static PropertyInfo[]? ResolveSourcePath(string parameterName, Type parameterType)
    {
        var pascal = char.ToUpperInvariant(parameterName[0]) + parameterName.Substring(1);
        var properties = typeof(TSource).GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.CanRead && p.GetIndexParameters().Length == 0)
            .ToList();
 
        var match = properties.FirstOrDefault(p => p.Name == parameterName)
                    ?? properties.FirstOrDefault(p => p.Name == pascal)
                    ?? properties.FirstOrDefault(p => string.Equals(p.Name, parameterName, StringComparison.OrdinalIgnoreCase));
 
        if (match != null)
            return new[] { match };
 
        return Flattening.Resolve(typeof(TSource), pascal, parameterType);
    }
 
    // Null-safe reader for a property path; a null intermediate yields null.
    private static Func<object, object?> CompileReader(PropertyInfo[] path)
    {
        var source = Expression.Parameter(typeof(object), "source");
 
        Expression Build(Expression current, int index)
        {
            var property = Expression.Property(current, path[index]);
            if (index == path.Length - 1)
                return Expression.Convert(property, typeof(object));
 
            if (property.Type.IsValueType)
                return Build(property, index + 1);
 
            var temp = Expression.Variable(property.Type);
            return Expression.Block(
                new[] { temp },
                Expression.Assign(temp, property),
                Expression.Condition(
                    Expression.Equal(temp, Expression.Constant(null, property.Type)),
                    Expression.Constant(null, typeof(object)),
                    Build(temp, index + 1)));
        }
 
        return Expression.Lambda<Func<object, object?>>(Build(Expression.Convert(source, typeof(TSource)), 0), source).Compile();
    }
 
    private static object? DefaultFor(ParameterInfo parameter)
    {
        if (parameter.HasDefaultValue && parameter.DefaultValue is not DBNull && parameter.DefaultValue is not Missing)
        {
            var value = parameter.DefaultValue;
            var underlying = Nullable.GetUnderlyingType(parameter.ParameterType) ?? parameter.ParameterType;
 
            // The compiler stores an enum default as its underlying integer.
            if (value != null && underlying.IsEnum)
                value = Enum.ToObject(underlying, value);
 
            return NullToDefault(value, parameter.ParameterType);
        }
 
        return NullToDefault(null, parameter.ParameterType);
    }
 
    private static object? NullToDefault(object? value, Type parameterType)
        => value == null && parameterType.IsValueType && Nullable.GetUnderlyingType(parameterType) == null
            ? Activator.CreateInstance(parameterType)
            : value;
 
    private bool IsDirect(Type sourceType, Type parameterType)
        => !CollectionHelper.IsCollectionType(sourceType) && !CollectionHelper.IsCollectionType(parameterType)
           && (Nullable.GetUnderlyingType(parameterType) ?? parameterType).IsAssignableFrom(Nullable.GetUnderlyingType(sourceType) ?? sourceType)
           && !_allMappings.Any(m => m.CanHandle(sourceType, parameterType));
 
    private bool IsCompatible(Type sourceType, Type parameterType)
    {
        if ((Nullable.GetUnderlyingType(parameterType) ?? parameterType).IsAssignableFrom(Nullable.GetUnderlyingType(sourceType) ?? sourceType))
            return true;
 
        if (_allMappings.Any(m => m.CanHandle(sourceType, parameterType)))
            return true;
 
        if (CollectionHelper.IsCollectionType(sourceType) && CollectionHelper.IsCollectionType(parameterType))
        {
            var sourceItem = CollectionHelper.GetItemType(sourceType);
            var parameterItem = CollectionHelper.GetItemType(parameterType);
            return sourceItem != null && parameterItem != null
                   && (parameterItem.IsAssignableFrom(sourceItem) || _allMappings.Any(m => m.CanHandle(sourceItem, parameterItem)));
        }
 
        return false;
    }
 
    // Converts a resolved value to the parameter type: collections are copied into the requested shape,
    // a configured map runs through the full pipeline, an already-assignable value is passed through.
    // A value read from a source member is matched by that member's declared type, as Map does for settable members
    // (so a Dog held in an Animal property uses the Animal map); the runtime type is only a fallback.
    private object? ConvertArgument(object? value, ParameterInfo parameter, MappingContext context, Type? declaredType = null)
    {
        var parameterType = parameter.ParameterType;
        if (value == null)
            return NullToDefault(null, parameterType);
 
        var runtimeType = value.GetType();
        var valueType = declaredType ?? runtimeType;
 
        if (CollectionHelper.IsCollectionType(valueType) && CollectionHelper.IsCollectionType(parameterType))
        {
            var collection = MapNestedCollection(value, valueType, parameterType, context);
            if (collection != null)
                return collection;
        }
 
        var mapping = GetMapping(valueType, parameterType);
        if (mapping != null)
            return MapThroughPipeline(value, valueType, parameterType, mapping, context);
 
        if (valueType != runtimeType && GetMapping(runtimeType, parameterType) is { } runtimeMapping)
            return MapThroughPipeline(value, runtimeType, parameterType, runtimeMapping, context);
 
        if ((Nullable.GetUnderlyingType(parameterType) ?? parameterType).IsInstanceOfType(value))
            return value;
 
        throw new InvalidOperationException(
            $"Cannot pass a {runtimeType.Name} to constructor parameter '{parameter.Name}' ({parameterType.Name}) of {typeof(TDestination).Name}. " +
            $"Add CreateMap<{runtimeType.Name}, {parameterType.Name}>() or map the parameter with ForCtorParam.");
    }
 
    private sealed class ConstructingKeyComparer : IEqualityComparer<(object Source, Type Destination)>
    {
        public static readonly ConstructingKeyComparer Instance = new();
 
        public bool Equals((object Source, Type Destination) x, (object Source, Type Destination) y)
            => ReferenceEquals(x.Source, y.Source) && x.Destination == y.Destination;
 
        public int GetHashCode((object Source, Type Destination) key)
            => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(key.Source) ^ key.Destination.GetHashCode();
    }
}
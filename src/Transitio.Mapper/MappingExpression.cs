#nullable enable
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
 
namespace Transitio.Mapper;
 
public partial class MappingExpression<TSource, TDestination> : IMappingDefinition, IProjectableMapping
{
    private Func<TSource, TDestination>? _compiledFunc;
    private Func<TSource, TDestination>? _customFunc;
    private Action<TSource, TDestination>? _compiledAssign;
    private Action<TSource, TDestination>? _compiledAssignUnbound;
    private Func<TDestination>? _factory;
 
    private readonly TypeMap _typeMap;
    private readonly Dictionary<(Type, Type), TypeMap> _typeMaps;
 
    private readonly List<IMappingDefinition> _allMappings;
 
    // Thread-safe: the mapper is registered as a singleton and may be used concurrently;
    // this cache is populated during  Map() (via GetMaping) at runtime.
    private readonly ConcurrentDictionary<(Type, Type), IMappingDefinition?> _mappingCache = new();
 
    public MappingExpression(
     TypeMap typeMap,
     Dictionary<(Type, Type), TypeMap> typeMaps,
     List<IMappingDefinition> mappings)
    {
        _typeMap = typeMap;
        _typeMaps = typeMaps;
        _allMappings = mappings;
    }
 
    bool IProjectableMapping.UsesCustomFunction => _customFunc != null;
 
    // ✅ Custom mapping
    public MappingExpression<TSource, TDestination> Using(Func<TSource, TDestination> func)
    {
        _customFunc = func;
        return this;
    }
 
    /// <summary>
    /// Runs <paramref name="action"/> on the destination before any member is mapped: a new instance is
    /// created first (or the supplied one, for <c>Map(source, destination)</c>), so the hook can seed
    /// defaults that the mapped members then overwrite. A member that is <c>Ignore</c>d, or whose
    /// <c>Condition</c> is false, is reset after the hook as it is without hooks - seed those in
    /// <see cref="AfterMap(Action{TSource, TDestination})"/>. Hooks run in registration order, base
    /// (<c>Include</c>d) maps first. Not run when <c>ConvertUsing</c> or <c>Using</c> replaces the mapping.
    /// </summary>
    public MappingExpression<TSource, TDestination> BeforeMap(Action<TSource, TDestination> action)
    {
        if (action == null) throw new ArgumentNullException(nameof(action));
        _typeMap.BeforeMapActions.Add((s, d, _) => action((TSource)s, (TDestination)d));
        return this;
    }
 
    /// <summary><see cref="BeforeMap(Action{TSource, TDestination})"/> with access to the mapping context.</summary>
    public MappingExpression<TSource, TDestination> BeforeMap(Action<TSource, TDestination, IMappingContext> action)
    {
        if (action == null) throw new ArgumentNullException(nameof(action));
        _typeMap.BeforeMapActions.Add((s, d, ctx) => action((TSource)s, (TDestination)d, ctx));
        return this;
    }
 
    /// <summary>
    /// Runs <paramref name="action"/> after every member, including <c>ForMember</c> results, has been
    /// mapped, so it sees (and may adjust) the final destination. Runs once per mapped object, i.e. once
    /// per collection element. Hooks run in registration order, base (<c>Include</c>d) maps first. Not run
    /// when <c>ConvertUsing</c> replaces the mapping; with <c>Using</c> it still runs on the produced object.
    /// </summary>
    public MappingExpression<TSource, TDestination> AfterMap(Action<TSource, TDestination> action)
    {
        if (action == null) throw new ArgumentNullException(nameof(action));
        _typeMap.AfterMapActions.Add((s, d, _) => action((TSource)s, (TDestination)d));
        return this;
    }
 
    /// <summary><see cref="AfterMap(Action{TSource, TDestination})"/> with access to the mapping context.</summary>
    public MappingExpression<TSource, TDestination> AfterMap(Action<TSource, TDestination, IMappingContext> action)
    {
        if (action == null) throw new ArgumentNullException(nameof(action));
        _typeMap.AfterMapActions.Add((s, d, ctx) => action((TSource)s, (TDestination)d, ctx));
        return this;
    }
 
    /// <summary>
    /// Specifies a type converter to handle the entire type transformation.
    /// The converter type will be instantiated when mapping occurs.
    /// </summary>
    /// <typeparam name="TConverter">The converter type implementing ITypeConverter&lt;TSource, TDestination&gt;</typeparam>
    public MappingExpression<TSource, TDestination> ConvertUsing<TConverter>()
        where TConverter : ITypeConverter<TSource, TDestination>
    {
        _typeMap.ConverterType = typeof(TConverter);
        _typeMap.ConverterInstance = null;
        _typeMap.ConverterDelegate = null;
        return this;
    }
 
    /// <summary>
    /// Specifies a pre-instantiated type converter to handle the entire type transformation.
    /// </summary>
    /// <param name="converter">The converter instance to use</param>
    public MappingExpression<TSource, TDestination> ConvertUsing(ITypeConverter<TSource, TDestination> converter)
    {
        _typeMap.ConverterInstance = converter;
        _typeMap.ConverterType = null;
        _typeMap.ConverterDelegate = null;
        return this;
    }
 
    /// <summary>
    /// Specifies a custom delegate converter to handle the entire type transformation.
    /// The delegate receives the source and mapping context for full control.
    /// </summary>
    /// <param name="converter">The converter delegate</param>
    public MappingExpression<TSource, TDestination> ConvertUsing(Func<TSource, IMappingContext, TDestination> converter)
    {
        _typeMap.ConverterDelegate = converter;
        _typeMap.ConverterInstance = null;
        _typeMap.ConverterType = null;
        return this;
    }
 
    /// <summary>
    /// Includes mappings from a base/parent type, applying them before derived type mappings.
    /// The derived type mappings can override base mappings through ForMember configurations.
    /// </summary>
    /// <typeparam name="TBaseSource">The base source type</typeparam>
    /// <typeparam name="TBaseDestination">The base destination type</typeparam>
    public MappingExpression<TSource, TDestination> Include<TBaseSource, TBaseDestination>()
    {
        // Validate that base types are actually base types of source/destination
        if (!typeof(TBaseSource).IsAssignableFrom(typeof(TSource)))
        {
            throw new InvalidOperationException(
                $"Cannot include mapping {typeof(TBaseSource).Name} -> {typeof(TBaseDestination).Name}: " +
                $"{typeof(TBaseSource).Name} is not a base type of {typeof(TSource).Name}");
        }
 
        var includedKey = (typeof(TBaseSource), typeof(TBaseDestination));
 
        // Check for circular includes
        if (WouldCreateCircularInclude(includedKey, new HashSet<(Type, Type)>()))
        {
            throw new InvalidOperationException(
                $"Circular include detected: {typeof(TSource).Name} -> {typeof(TDestination).Name} " +
                $"includes {typeof(TBaseSource).Name} -> {typeof(TBaseDestination).Name}");
        }
 
        _typeMap.IncludedMaps.Add(includedKey);
        return this;
    }
 
    /// <summary>
    /// Includes mappings from a base type. Alias for Include for explicit base class mapping.
    /// </summary>
    /// <typeparam name="TBaseSource">The base source type</typeparam>
    /// <typeparam name="TBaseDestination">The base destination type</typeparam>
    public MappingExpression<TSource, TDestination> IncludeBase<TBaseSource, TBaseDestination>()
    {
        return Include<TBaseSource, TBaseDestination>();
    }
 
    private bool WouldCreateCircularInclude(
        (Type, Type) includedKey,
        HashSet<(Type, Type)> visited)
    {
        if (visited.Contains(includedKey))
            return true;
 
        visited.Add(includedKey);
 
        if (_typeMaps.TryGetValue(includedKey, out var includedTypeMap))
        {
            foreach (var nestedInclude in includedTypeMap.IncludedMaps)
            {
                if (WouldCreateCircularInclude(nestedInclude, new HashSet<(Type, Type)>(visited)))
                    return true;
            }
        }
 
        return false;
    }
 
    // ✅ Single correct implementation
    public bool CanHandle(System.Type sourceType, System.Type destinationType)
    {
        return sourceType == typeof(TSource) &&
               destinationType == typeof(TDestination);
    }
 
    public object Map(object source, MappingContext context)
    {
        // The cache is keyed by source only, so an entry of another type (the source mapped to a different
        // destination, e.g. a constructor argument taken from the source itself) is not this mapping's result.
        if (context.TryGetMapped(source, typeof(TDestination), out var cached))
            return cached;
 
        var customFunc = _customFunc;
        if (customFunc != null)
        {
            var customResult = customFunc((TSource)source);
            context.SetMapped(source, typeof(TDestination), customResult!);
            return customResult!;
        }
 
        // No parameterless constructor (or ConstructUsing): build the instance through the plan, then map the
        // members the constructor did not bind. Same flow as map-into-existing, so BeforeMap sees the instance.
        if (UsesConstructor)
        {
            var constructed = (TDestination)Construct(source, context);
            return MapInto((TSource)source, constructed, context, ((IConstructingMapping)this).BoundMembers)!;
        }
 
        // BeforeMap hooks need the destination before members are mapped, so create it first and
        // populate it through the same path as Map(source, destination).
        if (MappingHooks.Any(_typeMaps, _typeMap, before: true))
        {
            var created = (_factory ??= BuildFactory())();
            return MapInto((TSource)source, created, context)!;
        }
 
        var compiled = _compiledFunc ??= BuildExpression();
        var result = compiled((TSource)source);
        context.SetMapped(source, typeof(TDestination), result!);
 
        ApplyNestedMappings(source, result!, context);
 
        return result!;
    }
 
    // Maps every non-simple destination property (nested objects/collections) from source onto
    // an already-constructed result. Shared by Map() and MapInto() so both the create-new and
    // map-into-existing-instance paths apply the same nested-mapping rules.
    private void ApplyNestedMappings(object source, object result, MappingContext context, IReadOnlySet<string>? bound = null)
    {
        foreach (var destProp in typeof(TDestination).GetProperties())
        {
            if (!destProp.CanWrite)
                continue;
 
            if (bound != null && bound.Contains(destProp.Name))
                continue;
 
            var sourceProp = typeof(TSource).GetProperty(destProp.Name);
 
            if (sourceProp == null)
                continue;
 
            if (IsSimpleType(destProp.PropertyType))
                continue;
 
            var sourceValue = sourceProp.GetValue(source);
 
            if (sourceValue == null)
                continue;
 
            // Auto-map nested collection properties (e.g. List<Order> -> List<OrderDto>).
            if (CollectionHelper.IsCollectionType(sourceProp.PropertyType) && CollectionHelper.IsCollectionType(destProp.PropertyType))
            {
                var mappedCollection = MapNestedCollection(sourceValue, sourceProp.PropertyType, destProp.PropertyType, context);
                if (mappedCollection != null)
                {
                    destProp.SetValue(result, mappedCollection);
                }
                continue;
            }
 
            var mapping = GetMapping(sourceProp.PropertyType, destProp.PropertyType);
 
            if (mapping != null)
            {
                var mappedValue = MapThroughPipeline(sourceValue, sourceProp.PropertyType, destProp.PropertyType, mapping, context);
                destProp.SetValue(result, mappedValue);
            }
        }
    }
 
    /// <summary>
    /// Maps <paramref name="source"/> onto an existing <paramref name="destination"/> instance in
    /// place — the compiled-assignment counterpart of <see cref="Map(object, MappingContext)"/>,
    /// which allocates a new instance via <see cref="BuildExpression"/>. Nested object/collection
    /// properties are still freshly allocated by <see cref="ApplyNestedMappings"/>; only the
    /// top-level destination instance is reused.
    /// </summary>
    internal TDestination MapInto(TSource source, TDestination destination, MappingContext context, IReadOnlySet<string>? bound = null)
    {
        if (context.TryGetMappedExact(source!, typeof(TDestination), out var cached))
            return (TDestination)cached;
 
        context.SetMapped(source!, typeof(TDestination), destination!);
 
        MappingHooks.Run(_typeMaps, _typeMap, before: true, source!, destination!, context);
 
        var assign = bound is { Count: > 0 }
            ? _compiledAssignUnbound ??= BuildAssignExpression(bound)
            : _compiledAssign ??= BuildAssignExpression(null);
        assign(source, destination);
 
        ApplyNestedMappings(source!, destination!, context, bound);
 
        return destination;
    }
 
    void IMappingDefinition.MapInto(object source, object destination, MappingContext context)
        => MapInto((TSource)source, (TDestination)destination, context);
 
    public MappingExpression<TSource, TDestination> ForMember<TMember>(
    Expression<Func<TDestination, TMember>> dest,
    Action<MemberOptions<TSource>> config)
    {
        // ✅ Extract property name
        var member = dest.Body as MemberExpression;
 
        if (member == null && dest.Body is UnaryExpression unary)
        {
            member = unary.Operand as MemberExpression;
        }
 
        if (member == null)
            throw new InvalidOperationException("Invalid expression");
 
        var propName = member.Member.Name;
 
        // ✅ Get or create PropertyMap
        if (!_typeMap.PropertyMaps.TryGetValue(propName, out var propertyMap))
        {
            propertyMap = new PropertyMap
            {
                DestinationProperty = propName
            };
 
            _typeMap.PropertyMaps[propName] = propertyMap;
        }
 
        // ✅ Apply configuration
        var options = new MemberOptions<TSource>(propertyMap);
 
        config(options);
 
        if (propertyMap.NullSubstitute != null)
            ValidateNullSubstitute(propName, typeof(TMember), propertyMap.NullSubstitute);
 
        return this;
    }
 
    // Fail at configuration time, not on the first null, when the substitute can't be assigned to the member.
    // The factory is invoked once here to check the type it produces.
    private static void ValidateNullSubstitute(string member, Type memberType, Func<object> substitute)
    {
        var value = substitute();
        var target = Nullable.GetUnderlyingType(memberType) ?? memberType;
 
        if (value == null || !target.IsInstanceOfType(value))
            throw new InvalidOperationException(
                $"NullSubstitute for '{member}' must produce a non-null {memberType.Name}, " +
                $"but produced {(value == null ? "null" : value.GetType().Name)}.");
    }
 
    public MappingExpression<TDestination, TSource> ReverseMap()
    {
        var reverseKey = (_typeMap.DestinationType, _typeMap.SourceType);
 
        // ✅ Check if mapping already exists
        if (_typeMaps.TryGetValue(reverseKey, out var existing))
        {
            var existingExpression = new MappingExpression<TDestination, TSource>(existing, _typeMaps, _allMappings);
 
            if (!_allMappings.Any(m => m.CanHandle(_typeMap.DestinationType, _typeMap.SourceType)))
            {
                _allMappings.Add(existingExpression);
            }
 
            return existingExpression;
        }
 
        // ✅ Create reverse TypeMap
        var reverseTypeMap = new TypeMap
        {
            SourceType = _typeMap.DestinationType,
            DestinationType = _typeMap.SourceType
        };
 
        // ✅ OPTIONAL: Copy simple property mappings
        foreach (var kvp in _typeMap.PropertyMaps)
        {
            var original = kvp.Value;
 
            // ⚠️ Only reverse simple mappings (not custom functions)
            if (!original.Ignore && original.CustomMapping == null)
            {
                reverseTypeMap.PropertyMaps[kvp.Key] = new PropertyMap
                {
                    DestinationProperty = kvp.Key
                };
            }
        }
 
        // ✅ Register reverse mapping
        _typeMaps[reverseKey] = reverseTypeMap;
 
        var reverseExpression = new MappingExpression<TDestination, TSource>(reverseTypeMap, _typeMaps, _allMappings);
        _allMappings.Add(reverseExpression);
 
        return reverseExpression;
    }
 
    // The simple-member matching rule shared by BuildExpression (new-instance) and
    // BuildAssignExpression (map-into-existing-instance): a writable destination property with a
    // same-name source property of a "simple" (directly assignable) type.
    private IEnumerable<(PropertyInfo DestProp, PropertyInfo SourceProp)> GetSimpleMemberPairs(IReadOnlySet<string>? bound = null)
    {
        foreach (var destProp in typeof(TDestination).GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (!destProp.CanWrite)
                continue;
 
            if (bound != null && bound.Contains(destProp.Name))
                continue;
 
            var sourceProp = typeof(TSource).GetProperty(destProp.Name);
 
            if (sourceProp == null)
                continue;
 
            if (!IsSimpleType(destProp.PropertyType))
                continue;
 
            yield return (destProp, sourceProp);
        }
    }
 
    // Destination members with no same-named source member that the flattening convention resolves
    // to a nested source path (CustomerAddressCity <- Customer.Address.City). A ForMember that maps or
    // ignores the member takes precedence, so it isn't flattened.
    private IEnumerable<(PropertyInfo DestProp, PropertyInfo[] Path)> GetFlattenedMembers(IReadOnlySet<string>? bound = null)
    {
        foreach (var destProp in typeof(TDestination).GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (!destProp.CanWrite || !IsSimpleType(destProp.PropertyType))
                continue;
 
            if (bound != null && bound.Contains(destProp.Name))
                continue;
 
            if (typeof(TSource).GetProperty(destProp.Name) != null)
                continue;
 
            if (_typeMap.PropertyMaps.TryGetValue(destProp.Name, out var map) &&
                (map.Ignore || map.CustomMapping != null || map.CustomMappingWithContext != null))
                continue;
 
            var path = Flattening.Resolve(typeof(TSource), destProp.Name, destProp.PropertyType);
            if (path != null)
                yield return (destProp, path);
        }
    }
 
    // Null-safe assignment of a flattened path (create-new and map-into-existing): a null intermediate
    // skips the assignment so the destination keeps whatever it already had.
    private static Expression AssignFlattened(
        Expression current, PropertyInfo[] path, int index, Expression destination, PropertyInfo destProp)
    {
        var prop = Expression.Property(current, path[index]);
 
        if (index == path.Length - 1)
        {
            Expression value = prop.Type == destProp.PropertyType ? prop : Expression.Convert(prop, destProp.PropertyType);
            return Expression.Assign(Expression.Property(destination, destProp), value);
        }
 
        var temp = Expression.Variable(prop.Type);
        return Expression.Block(
            new[] { temp },
            Expression.Assign(temp, prop),
            Expression.IfThen(
                Expression.NotEqual(temp, Expression.Constant(null, prop.Type)),
                AssignFlattened(temp, path, index + 1, destination, destProp)));
    }
 
    private static Func<TDestination> BuildFactory()
        => Expression.Lambda<Func<TDestination>>(Expression.New(typeof(TDestination))).Compile();
 
    // ✅ Expression builder
    private Func<TSource, TDestination> BuildExpression()
    {
        var sourceParam = Expression.Parameter(typeof(TSource), "src");
 
        var bindings = GetSimpleMemberPairs()
            .Select(p => (MemberBinding)Expression.Bind(p.DestProp, Expression.Property(sourceParam, p.SourceProp)))
            .ToList();
 
        Expression body = Expression.MemberInit(
            Expression.New(typeof(TDestination)),
            bindings
        );
 
        // Flattened members are assigned after construction so a null intermediate skips the write
        // (the member keeps its initializer value), exactly as on the map-into-existing path.
        var flattened = GetFlattenedMembers().ToList();
        if (flattened.Count > 0)
        {
            var created = Expression.Variable(typeof(TDestination), "created");
            var steps = new List<Expression> { Expression.Assign(created, body) };
            steps.AddRange(flattened.Select(f => AssignFlattened(sourceParam, f.Path, 0, created, f.DestProp)));
            steps.Add(created);
            body = Expression.Block(new[] { created }, steps);
        }
 
        var lambda = Expression.Lambda<Func<TSource, TDestination>>(body, sourceParam);
 
        return lambda.Compile();
    }
 
    // Assign-based counterpart of BuildExpression: writes directly into an existing destination
    // parameter instead of Expression.New/MemberInit, so Map(source, destination) can populate an
    // instance the caller already owns.
    private Action<TSource, TDestination> BuildAssignExpression(IReadOnlySet<string>? bound)
    {
        var sourceParam = Expression.Parameter(typeof(TSource), "src");
        var destParam = Expression.Parameter(typeof(TDestination), "dest");
 
        var assignments = GetSimpleMemberPairs(bound)
            .Select(p => (Expression)Expression.Assign(
                Expression.Property(destParam, p.DestProp),
                Expression.Property(sourceParam, p.SourceProp)))
            .ToList();
 
        assignments.AddRange(GetFlattenedMembers(bound)
            .Select(f => AssignFlattened(sourceParam, f.Path, 0, destParam, f.DestProp)));
 
        // Expression.Block requires at least one expression; guard the no-simple-members case.
        if (assignments.Count == 0)
            assignments.Add(Expression.Empty());
 
        var body = Expression.Block(assignments);
        var lambda = Expression.Lambda<Action<TSource, TDestination>>(body, sourceParam, destParam);
 
        return lambda.Compile();
    }
 
    private static bool IsSimpleType(System.Type type) => Flattening.IsSimpleType(type);
 
    private IMappingDefinition? GetMapping(Type sourceType, Type destType)
    {
        var key = (sourceType, destType);
 
        if (_mappingCache.TryGetValue(key, out var mapping))
            return mapping;
 
        if (!_typeMaps.ContainsKey(key))
        {
            _mappingCache[key] = null;
            return null;
        }
 
        mapping = _allMappings.FirstOrDefault(m => m.CanHandle(sourceType, destType));
        _mappingCache[key] = mapping;
        return mapping;
    }
 
    // Route nested mapping through the mapper's full pipeline so the nested type's own
    // ConvertUsing / ForMember / Ignore / Condition / ignore-null settings are applied.
    // Fall back to the raw definition if the context has no TransitioMapper attached.
    private static object MapThroughPipeline(
        object source,
        Type sourceType,
        Type destType,
        IMappingDefinition mapping,
        MappingContext context)
    {
        return context.Mapper is TransitioMapper mapper
        ? mapper.MapWithContext(source, sourceType, destType, context)
        : mapping.Map(source, context);
    }
 
    // Maps a nested collection property, reusing element type maps and the shared mapping context
    // (so cycle detection still applies). Elements with a configured map are mapped; elements without
    // one are copied as-is when the destination's element type accepts them (strings, numbers, enums,
    // Guids, same-typed objects, ...). Returns null - leaving the destination at its default - for
    // dictionaries, element types that need a mapping that doesn't exist, or unsupported shapes.
    private object? MapNestedCollection(object sourceValue, Type sourceType, Type destType, MappingContext context)
    {
        if (CollectionHelper.IsDictionary(sourceType) || CollectionHelper.IsDictionary(destType))
            return null;
 
        var srcItemType = CollectionHelper.GetItemType(sourceType);
        var destItemType = CollectionHelper.GetItemType(destType);
 
        if (srcItemType == null || destItemType == null)
            return null;
 
        var itemMapping = GetMapping(srcItemType, destItemType);
 
        if (itemMapping == null && !destItemType.IsAssignableFrom(srcItemType))
            return null;
 
        var list = CollectionHelper.NewList(destItemType);
 
        foreach (var item in (System.Collections.IEnumerable)sourceValue)
        {
            list.Add(item == null || itemMapping == null
                ? item
                : MapThroughPipeline(item, srcItemType, destItemType, itemMapping, context));
        }
 
        return CollectionHelper.Build(destType, destItemType, list);
    }
}
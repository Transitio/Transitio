#nullable enable
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
 
namespace Transitio.Mapper;
 
public class TransitioMapper : IMapper, IProjectionMapper
{
    private readonly List<IMappingDefinition> _mappings;
 
    // ✅ NEW: TypeMaps (for ForMember, Ignore, etc.)
    private readonly Dictionary<(Type, Type), TypeMap> _typeMaps;
 
    private readonly bool _ignoreNullValues;
 
    //optional factory for instantiating type-based converters
    //when supplied (e.g. by Transitio.Dependency), converters can have constructor
    // dependencies resolved from the DI container. otherwise we fall back to Activator.
    private readonly Func<Type, object>? _converterFactory;
 
    //CACHE (Key =(source, destination)); compiled pipeline takes the shared context.
    private readonly ConcurrentDictionary<(Type, Type), Func<object, MappingContext, object>> _cache = new();
 
    public TransitioMapper(
        List<IMappingDefinition> mappings,
        Dictionary<(Type, Type), TypeMap> typeMaps,
        bool ignoreNullValues,
        Func<Type, object>? converterFactory = null)
    {
        _mappings = mappings;
        _typeMaps = typeMaps;
        _ignoreNullValues = ignoreNullValues;
        _converterFactory = converterFactory;
    }
 
    private readonly ConcurrentDictionary<(Type, Type), System.Linq.Expressions.LambdaExpression> _projections = new();
 
    /// <inheritdoc />
    public System.Linq.Expressions.LambdaExpression GetProjection(Type sourceType, Type destinationType)
    {
        if (sourceType == null)
            throw new ArgumentNullException(nameof(sourceType));
        if (destinationType == null)
            throw new ArgumentNullException(nameof(destinationType));
 
        return _projections.GetOrAdd(
            (sourceType, destinationType),
            key => new ProjectionBuilder(_mappings, _typeMaps).Build(key.Item1, key.Item2));
    }
 
    /// <inheritdoc />
    public System.Linq.Expressions.Expression<Func<TSource, TDestination>> GetProjection<TSource, TDestination>()
        => (System.Linq.Expressions.Expression<Func<TSource, TDestination>>)GetProjection(typeof(TSource), typeof(TDestination));
 
    public TDestination Map<TDestination>(object source)
    {
        if (source == null)
            throw new ArgumentNullException(nameof(source));
 
        // One  context per top-level call; shared across the whole object graph so
        // nested mapping reuses cycle detection and the full mapping pipeline.
        var context = new MappingContext { Mapper = this };
 
        return (TDestination)MapCore(source, source.GetType(), typeof(TDestination), context);
    }
 
    // Full mapping pipeline (converter /property maps / ignore-null) for a single
    // object, resuing an existing context. Used for both top level and nested mapping
    // so that a nested type's own ConvertUsing / ForMember / Ignore / Condition apply.
    internal object MapWithContext(object source, Type sourceType, Type destType, MappingContext context)
    {
        return MapCore(source, sourceType, destType, context);
    }
 
    /// <summary>
    /// Maps <paramref name="source"/> onto the given <paramref name="destination"/> instance, in
    /// place, and returns it — useful for updating an already-tracked entity/DTO without
    /// allocating a new one. Unlike <see cref="Map{TDestination}(object)"/>, which creates a
    /// fresh destination, a property this call skips (<c>Ignore</c>, a failing <c>Condition</c>,
    /// or — with <c>SetIgnoreNullValues</c> — a null-sourced value) preserves whatever value was
    /// already on <paramref name="destination"/> before the call, instead of resetting it to the
    /// CLR default. Known limitations (v1): a <c>ConvertUsing</c> converter configured for the
    /// pair is not supported and throws; nested object/collection properties are still freshly
    /// allocated — only the top-level destination instance is reused.
    /// </summary>
    public TDestination Map<TSource, TDestination>(TSource source, TDestination destination)
    {
        if (source == null)
            throw new ArgumentNullException(nameof(source));
        if (destination == null)
            throw new ArgumentNullException(nameof(destination));
 
        var sourceType = typeof(TSource);
        var destType = typeof(TDestination);
 
        _typeMaps.TryGetValue((sourceType, destType), out var typeMap);
 
        if (typeMap != null &&
            (typeMap.ConverterInstance != null || typeMap.ConverterType != null || typeMap.ConverterDelegate != null))
        {
            throw new InvalidOperationException(
                $"Map({sourceType.Name}, {destType.Name}) into an existing instance does not support a " +
                "ConvertUsing converter in this version. Call Map<TDestination>(source) instead.");
        }
 
        var mapping = _mappings.FirstOrDefault(m => m.CanHandle(sourceType, destType));
        if (mapping == null)
            throw new InvalidOperationException($"Mapping not found: {sourceType.Name} → {destType.Name}");
 
        var context = new MappingContext { Mapper = this };
 
        return (TDestination)MapIntoExisting(
            source!, destination!, sourceType, destType, typeMap, context,
            (s, d, c) => mapping.MapInto(s, d, c), bound: null);
    }
 
    // Maps onto an instance that already exists - supplied by the caller (Map(source, destination)) or just
    // built by a constructor (constructor mapping). A member the mapping skips (Ignore, a failing Condition, a
    // null source under SetIgnoreNullValues) keeps whatever it already holds; `bound` names members a
    // constructor already filled, which are left alone entirely.
    private object MapIntoExisting(
        object source, object destination, Type sourceType, Type destType, TypeMap? typeMap,
        MappingContext context, Action<object, object, MappingContext> mapInto, IReadOnlySet<string>? bound)
    {
        // For an existing destination, skipping a property (Ignore / a failing Condition / a
        // null source value under SetIgnoreNullValues) means preserving whatever was already
        // there - unlike the create-new path, there is no synthetic "type default" to fall back
        // to. Snapshot those pre-existing values before MapInto's blind assignment (and
        // ApplyPropertyMaps' SetDefaultPropertyValue) overwrite them, then restore afterward.
        var preExisting = SnapshotValuesToPreserve(source, destination, sourceType, destType, typeMap, bound);
 
        mapInto(source, destination, context);
 
        if (typeMap != null)
            ApplyPropertyMaps(source, destination, typeMap, context, bound);
 
        foreach (var (prop, value) in preExisting)
            prop.SetValue(destination, value);
 
        // Last, so the hook sees (and can still adjust) the final destination.
        if (typeMap != null)
            MappingHooks.Run(_typeMaps, typeMap, before: false, source, destination, context);
 
        return destination;
    }
 
    // The configurations of one destination member in the order ApplyPropertyMaps applies them.
    private IEnumerable<PropertyMap> PropertyMapsInApplicationOrder(TypeMap typeMap, string name, HashSet<TypeMap> visited)
    {
        if (!visited.Add(typeMap))
            yield break;
 
        foreach (var (baseSourceType, baseDestType) in typeMap.IncludedMaps)
        {
            if (!_typeMaps.TryGetValue((baseSourceType, baseDestType), out var baseTypeMap))
                continue;
 
            foreach (var map in PropertyMapsInApplicationOrder(baseTypeMap, name, visited))
                yield return map;
        }
 
        if (typeMap.PropertyMaps.TryGetValue(name, out var own))
            yield return own;
 
        // Only the current include path guards against cycles: a base shared by two includes (a diamond) is
        // applied once per path by ApplyPropertyMaps, so it is replayed once per path too.
        visited.Remove(typeMap);
    }
 
    private Dictionary<System.Reflection.PropertyInfo, object?> SnapshotValuesToPreserve(
        object source, object destination, Type sourceType, Type destType, TypeMap? typeMap, IReadOnlySet<string>? bound = null)
    {
        var snapshot = new Dictionary<System.Reflection.PropertyInfo, object?>();
 
        foreach (var destProp in destType.GetProperties())
        {
            if (!destProp.CanWrite)
                continue;
 
            if (bound != null && bound.Contains(destProp.Name))
                continue;
 
            // Replay the maps in the order ApplyPropertyMaps applies them (included base maps first, the derived
            // map last): the last one that resets the member (Ignore, failed Condition) or sets it (MapFrom) wins.
            var preserve = false;
            var hasCustomMapping = false;
            var hasSubstitute = false;
 
            if (typeMap != null)
            {
                foreach (var map in PropertyMapsInApplicationOrder(typeMap, destProp.Name, new HashSet<TypeMap>()))
                {
                    if (map.Ignore || (map.Condition != null && !map.Condition(source)))
                    {
                        preserve = true;
                        hasCustomMapping = false;
                        continue;   // ApplyPropertyMaps resets the member and moves on: this map's NullSubstitute never runs
                    }
                    else if (map.CustomMapping != null || map.CustomMappingWithContext != null)
                    {
                        preserve = false;
                        hasCustomMapping = true;
                    }
 
                    // A configured NullSubstitute handles a null source itself, so don't preserve over it
                    // (a substitute applied after an earlier Ignore/failed Condition re-sets the member).
                    if (map.NullSubstitute != null)
                    {
                        hasSubstitute = true;
                        if (preserve && !hasCustomMapping && ReadSourceMember(source, destProp) == null)
                            preserve = false;
                    }
                }
            }
 
            if (!preserve && _ignoreNullValues && !hasSubstitute && !hasCustomMapping)
            {
                if (IsNullSourceMember(sourceType, destProp, source))
                    preserve = true;
            }
 
            if (preserve)
                snapshot[destProp] = destProp.GetValue(destination);
        }
 
        return snapshot;
    }
 
    private object MapCore(object source, Type sourceType, Type destType, MappingContext context)
    {
        // Cycle short-circuit: an object already mapped in this graph returns its result.
        if (context.TryGetMapped(source, destType, out var cached))
            return cached;
 
        // ✅ Collection support
        if (IsCollection(sourceType, destType))
            return MapCollection(source, sourceType, destType, context);
 
        var compiled = _cache.GetOrAdd((sourceType, destType), _ => BuildMappingFunc(sourceType, destType));
 
        return compiled(source, context);
    }
 
    // ✅ NEW: Centralized mapping logic
    private Func<object, MappingContext, object> BuildMappingFunc(Type sourceType, Type destType)
    {
        var mapping = _mappings.FirstOrDefault(m =>
            m.CanHandle(sourceType, destType));
 
        if (mapping == null)
            throw new InvalidOperationException(
                $"Mapping not found: {sourceType.Name} → {destType.Name}");
 
        var key = (sourceType, destType);
 
        _typeMaps.TryGetValue(key, out var typeMap);
 
        return (src, context) =>
        {
            // ✅ Check if converter is configured - execute it instead of property mapping
            if (typeMap != null && TryExecuteConverter(src, sourceType, destType, typeMap, context, out var convertedResult))
            {
                context.SetMapped(src, destType, convertedResult!);
                return convertedResult!;
            }
 
            // A destination without a parameterless constructor (or with ConstructUsing) is built first; the
            // members its constructor did not bind are then mapped as onto an existing instance.
            if (mapping is IConstructingMapping constructing && constructing.UsesConstructor)
            {
                var created = constructing.Construct(src, context);
                return MapIntoExisting(
                    src, created, sourceType, destType, typeMap, context,
                    constructing.MapRemaining,
                    constructing.BoundMembers);
            }
 
            // ✅ fallback result from existing mapping
            var result = mapping.Map(src, context);
 
            if (_ignoreNullValues)
            {
                ApplyIgnoreNullValues(src, result, sourceType, destType, typeMap ?? new TypeMap());
            }
 
            // ✅ apply advanced rules (ONLY if TypeMap exists)
            if (typeMap != null)
            {
                ApplyPropertyMaps(src, result, typeMap, context);
                MappingHooks.Run(_typeMaps, typeMap, before: false, src, result, context);
            }
 
            return result;
        };
    }
 
    // ✅ NEW: Try to execute a configured type converter
    private bool TryExecuteConverter(object source, Type sourceType, Type destType, TypeMap typeMap, MappingContext context, out object? result)
    {
        result = null;
 
        // ✅ Instance-based converter
        if (typeMap.ConverterInstance != null)
        {
            result = InvokeConverter(typeMap.ConverterInstance, sourceType, destType, source, context);
            return true;
        }
 
        // ✅ Type-based converter (auto-instantiate, optionally via DI factory)
        if (typeMap.ConverterType != null)
        {
            var converterInstance = _converterFactory != null
                ? _converterFactory(typeMap.ConverterType)
                : Activator.CreateInstance(typeMap.ConverterType);
 
            if (converterInstance == null)
            {
                throw new InvalidOperationException(
                    $"Could not create an instance of Converter '{typeMap.ConverterType.Name}' ." +
                    "If using a DI factory, ensure the converter type is registered."
                );
            }
            result = InvokeConverter(converterInstance, sourceType, destType, source, context);
            return true;
        }
 
        // ✅ Delegate-based converter
        if (typeMap.ConverterDelegate != null)
        {
            result = InvokeDelegateConverter(typeMap.ConverterDelegate, source, context);
            return true;
        }
 
        return false;
    }
 
    // Invoke a converter through its ITypeConverter<,> interface so that BOTH
    // implicit and explicit interface implementations dispatch correctly.
    private static object? InvokeConverter(object converter, Type sourceType, Type destType, object source, MappingContext context)
    {
        var convertMethod = ResolveConvertMethod(converter.GetType(), sourceType, destType);
        if (convertMethod == null)
            throw new InvalidOperationException($"Converter '{converter.GetType().Name}' does not implement ITypeConverter<{sourceType.Name}, {destType.Name}>");
 
        try
        {
            return convertMethod.Invoke(converter, new[] { source, context });
        }
        catch (System.Reflection.TargetInvocationException ex) when (ex.InnerException != null)
        {
            // Unwrap the inner exception for better error clarity
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
            throw; // Unreachable
        }
    }
 
    // Invoke a delegate based converter, surfacing the real exception rather than
    // swallowing it and silently falling back to property mapping.
    private static object? InvokeDelegateConverter(Delegate converterDelegate, object source, MappingContext context)
    {
        try
        {
            return converterDelegate.DynamicInvoke(source, context);
        }
        catch (System.Reflection.TargetInvocationException ex) when (ex.InnerException != null)
        {
            // Unwrap the inner exception for better error clarity
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
            throw; // Unreachable
        }
    }
 
    //Find the ITypeConverter<,>. Convert method matching the (source, dest) pair.
    private static System.Reflection.MethodInfo? ResolveConvertMethod(Type converterType, Type sourceType, Type destType)
    {
        System.Reflection.MethodInfo? fallback = null;
 
        foreach (var ifc in converterType.GetInterfaces())
        {
            if (!ifc.IsGenericType || ifc.GetGenericTypeDefinition() != typeof(ITypeConverter<,>))
                continue;
            var args = ifc.GetGenericArguments();
            var method = ifc.GetMethod("Convert");
 
            //
            if (args[0] == sourceType && args[1] == destType)
            {
                return method;
            }
            if (args[0].IsAssignableFrom(sourceType) && destType.IsAssignableFrom(args[1]))
            {
                fallback ??= method;
            }
        }
 
        return fallback;
    }
 
 
    // ✅ NEW: Apply ForMember / Ignore / Condition (with Include support)
    private void ApplyPropertyMaps(object source, object destination, TypeMap typeMap, MappingContext context, IReadOnlySet<string>? bound = null)
    {
        // ✅ First apply included type mappings (base type mappings)
        foreach (var (baseSourceType, baseDestType) in typeMap.IncludedMaps)
        {
            if (_typeMaps.TryGetValue((baseSourceType, baseDestType), out var baseTypeMap))
            {
                ApplyPropertyMaps(source, destination, baseTypeMap, context, bound);
            }
        }
 
        // ✅ Then apply derived type mappings (can override base mappings)
        var destType = destination.GetType();
 
        foreach (var prop in destType.GetProperties())
        {
            if (!prop.CanWrite)
                continue;
 
            if (bound != null && bound.Contains(prop.Name))
                continue;
 
            if (!typeMap.PropertyMaps.TryGetValue(prop.Name, out var map))
                continue;
 
            // ✅ Ignore
            if (map.Ignore)
            {
                SetDefaultPropertyValue(prop, destination);
                continue;
            }
 
            // ✅ Condition
            if (map.Condition != null && !map.Condition(source))
            {
                SetDefaultPropertyValue(prop, destination);
                continue;
            }
 
            // ✅ Custom Mapping (with context support)
            if (map.CustomMappingWithContext != null)
            {
                var value = map.CustomMappingWithContext(source, context) ?? map.NullSubstitute?.Invoke();
                prop.SetValue(destination, value);
            }
            // ✅ Custom Mapping (simple, backward compatible)
            else if (map.CustomMapping != null)
            {
                var value = map.CustomMapping(source) ?? map.NullSubstitute?.Invoke();
                prop.SetValue(destination, value);
            }
            // ✅ NullSubstitute on a convention-mapped (same-name or flattened) member
            else if (map.NullSubstitute != null && ReadSourceMember(source, prop) == null)
            {
                prop.SetValue(destination, map.NullSubstitute());
            }
        }
    }
 
    // The source value a convention-mapped member would take: same-named property, else its flattened path.
    private static object? ReadSourceMember(object source, System.Reflection.PropertyInfo destProp)
    {
        var sourceType = source.GetType();
        var sourceProp = sourceType.GetProperty(destProp.Name);
        if (sourceProp != null)
            return sourceProp.GetValue(source);
 
        var path = Flattening.Resolve(sourceType, destProp.Name, destProp.PropertyType);
        return path == null ? null : Flattening.Read(source, path);
    }
 
    private static readonly ConcurrentDictionary<Type, object> _defaultInstances = new();
 
    private void ApplyIgnoreNullValues(object source, object destination, Type sourceType, Type destType, TypeMap typeMap)
    {
        var defaultInstance = _defaultInstances.GetOrAdd(destType, t => Activator.CreateInstance(t)!);
 
        foreach (var destProp in destType.GetProperties())
        {
            if (!destProp.CanWrite)
                continue;
 
            if (!IsNullSourceMember(sourceType, destProp, source))
                continue;
 
            if (typeMap?.PropertyMaps.TryGetValue(destProp.Name, out var propertyMap) == true &&
            (propertyMap.CustomMapping != null || propertyMap.CustomMappingWithContext != null))
                continue;
 
            var currentValue = destProp.GetValue(destination);
            if (currentValue != null)
                continue;
 
            var defaultValue = destProp.GetValue(defaultInstance);
            destProp.SetValue(destination, defaultValue);
        }
    }
 
    // True when the destination member's source is null: the same-named source property, or - for a
    // flattened member - the leaf of its path. (A null *intermediate* isn't "null-sourced": flattened
    // members are simply not written then.)
    private static bool IsNullSourceMember(Type sourceType, System.Reflection.PropertyInfo destProp, object source)
    {
        var sourceProp = sourceType.GetProperty(destProp.Name);
        if (sourceProp != null)
            return IsNullSourceValue(sourceProp, source);
 
        var path = Flattening.Resolve(sourceType, destProp.Name, destProp.PropertyType);
        if (path == null)
            return false;
 
        var leaf = path[^1];
        if (!leaf.PropertyType.IsClass && Nullable.GetUnderlyingType(leaf.PropertyType) == null)
            return false;
 
        object? current = source;
        for (var i = 0; i < path.Length - 1 && current != null; i++)
            current = path[i].GetValue(current);
 
        return current != null && leaf.GetValue(current) == null;
    }
 
    // Shared by ApplyIgnoreNullValues (create-new path) and SnapshotValuesToPreserve
    // (map-into-existing path): a property is "null-sourced" when it's a reference/nullable-value
    // type and the source's value for it is actually null.
    private static bool IsNullSourceValue(System.Reflection.PropertyInfo sourceProp, object source)
    {
        if (!sourceProp.PropertyType.IsClass && Nullable.GetUnderlyingType(sourceProp.PropertyType) == null)
            return false;
 
        return sourceProp.GetValue(source) == null;
    }
 
    private void SetDefaultPropertyValue(System.Reflection.PropertyInfo prop, object destination)
    {
        var defaultValue = prop.PropertyType.IsValueType
            ? Activator.CreateInstance(prop.PropertyType)
            : null;
 
        prop.SetValue(destination, defaultValue);
    }
 
    // ✅ Detect collection types
    private bool IsCollection(System.Type sourceType, System.Type destType)
    {
        return typeof(System.Collections.IEnumerable).IsAssignableFrom(sourceType)
            && typeof(System.Collections.IEnumerable).IsAssignableFrom(destType)
            && sourceType != typeof(string)
            && destType != typeof(string);
    }
 
    // ✅ Handle collection mapping
    private object MapCollection(object source, System.Type sourceType, System.Type destType, MappingContext context)
    {
        var sourceEnumerable = (System.Collections.IEnumerable)source;
 
        if (CollectionHelper.IsDictionary(sourceType) || CollectionHelper.IsDictionary(destType))
            throw new InvalidOperationException("Mapping dictionaries is not supported");
 
        var sourceItemType = CollectionHelper.GetItemType(sourceType);
        var destItemType = CollectionHelper.GetItemType(destType);
 
        if (sourceItemType == null || destItemType == null)
            throw new InvalidOperationException("Only generic collections are supported");
 
        // Elements with a configured map run the full pipeline; elements the destination already
        // accepts (strings, numbers, same-typed objects, ...) are copied as-is.
        var needsMapping = !destItemType.IsAssignableFrom(sourceItemType)
            || _mappings.Any(m => m.CanHandle(sourceItemType, destItemType));
 
        var destinationList = CollectionHelper.NewList(destItemType);
 
        foreach (var item in sourceEnumerable)
        {
            // Each element runs the full pipeline (converters/ property maps) and shares the context.
            destinationList.Add(item == null || !needsMapping
                ? item
                : MapWithContext(item, sourceItemType, destItemType, context));
        }
 
        return CollectionHelper.Build(destType, destItemType, destinationList)
            ?? throw new InvalidOperationException($"Destination collection type '{destType.Name}' is not supported");
    }
}
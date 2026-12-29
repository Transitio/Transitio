#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
 
namespace Transitio.Mapper;
 
/// <summary>
/// Turns a configured map into <c>source =&gt; new Destination { ... }</c>. It applies the same rules as <c>Map</c>
/// (same-named members, flattening, nested maps, collections, constructor parameters, <c>Include</c>d base maps),
/// but emits expression trees a query provider can translate. Anything that only exists as a delegate
/// (<c>MapFrom(Func)</c>, <c>Condition</c>, <c>NullSubstitute</c>, hooks, converters, <c>Using</c>,
/// <c>ConstructUsing</c>) is refused with an error that names the map and the member, never skipped.
/// </summary>
internal sealed class ProjectionBuilder
{
    private static readonly MethodInfo SelectMethod = typeof(Enumerable).GetMethods()
        .Single(m => m.Name == nameof(Enumerable.Select) && m.GetParameters()[1].ParameterType.GetGenericArguments().Length == 2);
 
    private static readonly MethodInfo ToListMethod = typeof(Enumerable).GetMethod(nameof(Enumerable.ToList))!;
    private static readonly MethodInfo ToArrayMethod = typeof(Enumerable).GetMethod(nameof(Enumerable.ToArray))!;
 
    private readonly List<IMappingDefinition> _mappings;
    private readonly Dictionary<(Type, Type), TypeMap> _typeMaps;
 
    public ProjectionBuilder(List<IMappingDefinition> mappings, Dictionary<(Type, Type), TypeMap> typeMaps)
    {
        _mappings = mappings;
        _typeMaps = typeMaps;
    }
 
    public LambdaExpression Build(Type sourceType, Type destinationType)
    {
        var parameter = Expression.Parameter(sourceType, "s");
        var body = BuildMap(parameter, sourceType, destinationType, new List<(Type, Type)>());
        return Expression.Lambda(typeof(Func<,>).MakeGenericType(sourceType, destinationType), body, parameter);
    }
 
    private static InvalidOperationException Refuse(Type source, Type destination, string message)
        => new($"Cannot project {source.Name} -> {destination.Name}: {message}");
 
    // ---- one map
 
    private Expression BuildMap(Expression source, Type sourceType, Type destType, List<(Type, Type)> stack)
    {
        var key = (sourceType, destType);
 
        if (!_typeMaps.TryGetValue(key, out var typeMap))
            throw Refuse(sourceType, destType, "no map is configured for this pair (CreateMap).");
 
        if (stack.Contains(key))
            throw Refuse(sourceType, destType,
                "the maps reach themselves (" + string.Join(" -> ", stack.Append(key).Select(k => $"{k.Item1.Name}=>{k.Item2.Name}")) +
                "), and a projection is a finite expression tree. Ignore the member that closes the loop or map it with MapFromExpression.");
 
        stack.Add(key);
        try
        {
            CheckProjectable(typeMap, sourceType, destType);
 
            // Same rule as Map: a constructor plan only where `new T()` cannot work (a non-public parameterless one counts).
            var needsConstructor = !destType.IsValueType && !destType.IsAbstract && !destType.IsInterface
                                   && destType.GetConstructor(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, Type.EmptyTypes, null) == null;
 
            NewExpression create;
            IReadOnlySet<string> bound;
            if (needsConstructor)
                (create, bound) = BuildConstructorCall(source, sourceType, destType, typeMap, stack);
            else
            {
                create = Expression.New(destType);
                bound = new HashSet<string>();
            }
 
            var bindings = new List<MemberBinding>();
            foreach (var destProp in destType.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (destProp.GetIndexParameters().Length != 0 || destProp.SetMethod == null || bound.Contains(destProp.Name))
                    continue;
 
                var value = BuildMemberValue(source, sourceType, destType, destProp, typeMap, stack, needsConstructor);
                if (value != null)
                    bindings.Add(Expression.Bind(destProp, value));
            }
 
            return Expression.MemberInit(create, bindings);
        }
        finally
        {
            stack.RemoveAt(stack.Count - 1);
        }
    }
 
    // Whole-map features that cannot run inside a query.
    private void CheckProjectable(TypeMap typeMap, Type sourceType, Type destType)
    {
        if (typeMap.ConverterInstance != null || typeMap.ConverterType != null || typeMap.ConverterDelegate != null)
            throw Refuse(sourceType, destType, "the map uses ConvertUsing, which is a delegate or object the query provider cannot translate.");
 
        if (_mappings.FirstOrDefault(m => m.CanHandle(sourceType, destType)) is IProjectableMapping { UsesCustomFunction: true })
            throw Refuse(sourceType, destType, "the map uses Using(...), a delegate the query provider cannot translate.");
 
        if (typeMap.ConstructUsing != null)
            throw Refuse(sourceType, destType, "the map uses ConstructUsing, a delegate the query provider cannot translate.");
 
        if (MappingHooks.Any(_typeMaps, typeMap, before: true) || MappingHooks.Any(_typeMaps, typeMap, before: false))
            throw Refuse(sourceType, destType, "the map has BeforeMap/AfterMap hooks, which cannot run inside a query (there is no destination instance).");
    }
 
    // ---- members
 
    // The configuration for a destination member: the derived map first, then the included base maps (a later
    // Include overrides an earlier one), as Map applies them.
    private PropertyMap? FindMap(TypeMap typeMap, string name, StringComparison comparison, HashSet<TypeMap>? visited = null)
    {
        visited ??= new HashSet<TypeMap>();
        if (!visited.Add(typeMap))
            return null;
 
        foreach (var pair in typeMap.PropertyMaps)
        {
            if (string.Equals(pair.Key, name, comparison) && HasBehavior(pair.Value))
                return pair.Value;
        }
 
        for (var i = typeMap.IncludedMaps.Count - 1; i >= 0; i--)
        {
            if (_typeMaps.TryGetValue(typeMap.IncludedMaps[i], out var baseMap) && FindMap(baseMap, name, comparison, visited) is { } found)
                return found;
        }
 
        return null;
    }
 
    // An entry that configures nothing (an empty ForMember, or the one ReverseMap leaves) does not hide an included one.
    private static bool HasBehavior(PropertyMap map)
        => map.Ignore || map.Condition != null || map.NullSubstitute != null || map.CustomMapping != null || map.CustomMappingWithContext != null;
 
    private Expression? BuildMemberValue(
        Expression source, Type sourceType, Type destType, PropertyInfo destProp, TypeMap typeMap, List<(Type, Type)> stack, bool constructed)
    {
        var name = destProp.Name;
        var map = FindMap(typeMap, name, StringComparison.Ordinal);
 
        if (map != null)
        {
            // Map resets an ignored member to the CLR default (overwriting any initializer) on a destination created
            // with `new T()`, but leaves the initializer alone on a constructor-built one; do the same.
            if (map.Ignore)
                return constructed ? null : Expression.Default(destProp.PropertyType);
 
            RefuseUnsupported(map, sourceType, destType, name);
 
            if (map.CustomMapping != null || map.CustomMappingWithContext != null)
            {
                var custom = Inline(map.ProjectionExpression!, source);
                return ToTarget(custom, destProp.PropertyType, sourceType, destType, $"member '{name}'", stack, allowComplex: false);
            }
        }
 
        var sourceProp = sourceType.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .FirstOrDefault(p => p.Name == name && p.CanRead && p.GetIndexParameters().Length == 0);
 
        if (sourceProp != null)
        {
            var member = Expression.Property(source, sourceProp);
 
            if (Flattening.IsSimpleType(destProp.PropertyType))
                return ToTarget(member, destProp.PropertyType, sourceType, destType, $"member '{name}'", stack, allowComplex: false);
 
            return BuildComplex(member, sourceProp.PropertyType, destProp.PropertyType, sourceType, destType, name, stack);
        }
 
        if (Flattening.IsSimpleType(destProp.PropertyType))
        {
            var path = Flattening.Resolve(sourceType, name, destProp.PropertyType);
            if (path != null)
                return ToTarget(NullSafeChain(source, path, destProp.PropertyType), destProp.PropertyType, sourceType, destType, $"member '{name}'", stack, allowComplex: false);
        }
 
        return null;
    }
 
    private static void RefuseUnsupported(PropertyMap map, Type sourceType, Type destType, string member)
    {
        if (map.Condition != null)
            throw Refuse(sourceType, destType, $"member '{member}' has a Condition, a delegate the query provider cannot translate. Remove it or Ignore the member.");
 
        if (map.NullSubstitute != null)
            throw Refuse(sourceType, destType, $"member '{member}' has a NullSubstitute, which a projection does not support. Remove it or express the fallback in MapFromExpression (s => s.X ?? \"n/a\").");
 
        if ((map.CustomMapping != null || map.CustomMappingWithContext != null) && map.ProjectionExpression == null)
            throw Refuse(sourceType, destType, $"member '{member}' is mapped with a MapFrom delegate, which the query provider cannot translate. Use MapFromExpression(s => ...) or Ignore().");
    }
 
    // A flattened non-nullable value (`Customer.Age` into an int) is read through a nullable and coalesced to the
    // default, so a provider that yields NULL for a missing parent (EF left join) does not fail; Map gives the default.
    // A nullable destination keeps the NULL (Map gives null there too).
    private static Expression NullSafeChain(Expression source, PropertyInfo[] path, Type targetType)
    {
        var chain = Chain(source, path);
        var leaf = path[^1].PropertyType;
        if (path.Length > 1 && leaf.IsValueType && Nullable.GetUnderlyingType(leaf) == null
            && Nullable.GetUnderlyingType(targetType) == null)
            return Expression.Coalesce(Expression.Convert(chain, typeof(Nullable<>).MakeGenericType(leaf)), Expression.Default(leaf));
 
        return chain;
    }
 
    private static Expression Chain(Expression source, PropertyInfo[] path)
    {
        var current = source;
        foreach (var property in path)
            current = Expression.Property(current, property);
        return current;
    }
 
    // Replaces the lambda's parameter by the expression it is applied to.
    private static Expression Inline(LambdaExpression lambda, Expression source)
    {
        var parameter = lambda.Parameters[0];
        var replacement = parameter.Type == source.Type ? source : Expression.Convert(source, parameter.Type);
        return new ParameterReplacer(parameter, replacement).Visit(lambda.Body)!;
    }
 
    private sealed class ParameterReplacer : ExpressionVisitor
    {
        private readonly ParameterExpression _parameter;
        private readonly Expression _replacement;
 
        public ParameterReplacer(ParameterExpression parameter, Expression replacement)
        {
            _parameter = parameter;
            _replacement = replacement;
        }
 
        protected override Expression VisitParameter(ParameterExpression node) => node == _parameter ? _replacement : node;
    }
 
    // A simple value (or a MapFromExpression result): the same type, a widening to T?, or an assignable reference.
    private Expression ToTarget(
        Expression value, Type targetType, Type sourceType, Type destType, string what, List<(Type, Type)> stack, bool allowComplex)
    {
        if (value.Type == targetType)
            return value;
 
        if (Nullable.GetUnderlyingType(targetType) == value.Type)
            return Expression.Convert(value, targetType);
 
        if (!value.Type.IsValueType && !targetType.IsValueType && targetType.IsAssignableFrom(value.Type))
            return Expression.Convert(value, targetType);
 
        if (allowComplex && BuildComplex(value, value.Type, targetType, sourceType, destType, what, stack) is { } complex)
            return complex;
 
        throw Refuse(sourceType, destType,
            $"{what} is {value.Type.Name} but the destination is {targetType.Name}, and a query cannot convert between them. " +
            "Add CreateMap, or compute it with MapFromExpression.");
    }
 
    // ---- nested objects and collections
 
    private Expression? BuildComplex(
        Expression value, Type valueType, Type targetType, Type sourceType, Type destType, string member, List<(Type, Type)> stack)
    {
        if (CollectionHelper.IsCollectionType(valueType) && CollectionHelper.IsCollectionType(targetType))
        {
            if (CollectionHelper.IsDictionary(valueType) || CollectionHelper.IsDictionary(targetType))
                return null;
 
            var sourceItem = CollectionHelper.GetItemType(valueType);
            var destItem = CollectionHelper.GetItemType(targetType);
            if (sourceItem == null || destItem == null)
                return null;
 
            var itemMapped = _typeMaps.ContainsKey((sourceItem, destItem));
            if (!itemMapped && !destItem.IsAssignableFrom(sourceItem))
                return null;
 
            // Same items and an assignable collection (byte[], List<string>, IEnumerable<int>, ...): pass the value
            // through. Nothing to map, a NULL column stays null, and the provider reads it as a plain column.
            if (!itemMapped && sourceItem == destItem && targetType.IsAssignableFrom(valueType))
                return value.Type == targetType ? value : Expression.Convert(value, targetType);
 
            return BuildCollection(value, sourceItem, targetType, destItem, itemMapped, sourceType, destType, member, stack);
        }
 
        if (!_typeMaps.ContainsKey((valueType, targetType)))
            return null;
 
        var nested = BuildMap(value, valueType, targetType, stack);
 
        // Map leaves a member null when the source object is null; a plain `new Dto { ... }` would turn it into an
        // empty object, so guard nested objects. (Member chains are not guarded: see the docs.)
        if (valueType.IsValueType && Nullable.GetUnderlyingType(valueType) == null)
            return nested;
 
        return Expression.Condition(
            Expression.Equal(value, Expression.Constant(null, valueType)),
            Expression.Default(targetType),
            nested);
    }
 
    private Expression BuildCollection(
        Expression value, Type sourceItem, Type targetType, Type destItem, bool itemMapped,
        Type sourceType, Type destType, string member, List<(Type, Type)> stack)
    {
        Expression items;
        if (itemMapped)
        {
            var element = Expression.Parameter(sourceItem, "i");
            // No null check on the element: testing an entity for null makes the provider load all of its columns, and
            // a provider never yields null elements. (Over an in-memory sequence a null element throws; see the docs.)
            var body = BuildMap(element, sourceItem, destItem, stack);
 
            items = Expression.Call(SelectMethod.MakeGenericMethod(sourceItem, destItem), value, Expression.Lambda(body, element));
        }
        else if (sourceItem == destItem)
        {
            items = value;
        }
        else
        {
            var element = Expression.Parameter(sourceItem, "i");
            items = Expression.Call(
                SelectMethod.MakeGenericMethod(sourceItem, destItem), value, Expression.Lambda(Expression.Convert(element, destItem), element));
        }
 
        // No null check on the source collection: testing a navigation for null makes the provider load whole
        // entities instead of the mapped columns, and a provider yields an empty collection, never null. (Over an
        // in-memory sequence a null collection of mapped items throws; see the docs. Pass-through collections such as
        // byte[] or List<string> stay null without a check.)
        if (targetType.IsArray)
            return Expression.Call(ToArrayMethod.MakeGenericMethod(destItem), items);
 
        if (targetType.IsAssignableFrom(typeof(List<>).MakeGenericType(destItem)))
            return Expression.Call(ToListMethod.MakeGenericMethod(destItem), items);
 
        throw Refuse(sourceType, destType,
            $"{member} is a {targetType.Name}, a collection type a projection cannot build. Use List<T>, T[], IList<T>, ICollection<T>, IEnumerable<T>, IReadOnlyList<T> or IReadOnlyCollection<T>.");
    }
 
    // ---- constructor-built destinations
 
    private sealed class ParameterBinding
    {
        public string? Problem { get; init; }
        public string? Unsupported { get; init; }
        public string? BoundMember { get; init; }
        public Func<Expression> Build { get; init; } = () => throw new InvalidOperationException();
    }
 
    private (NewExpression Create, IReadOnlySet<string> Bound) BuildConstructorCall(
        Expression source, Type sourceType, Type destType, TypeMap typeMap, List<(Type, Type)> stack)
    {
        var constructors = destType.GetConstructors();
        if (constructors.Length == 0)
            throw Refuse(sourceType, destType, $"{destType.Name} has no public constructor.");
 
        var candidates = constructors
            .Select(c => (Constructor: c, Bindings: c.GetParameters().Select(p => BindParameter(p, source, sourceType, destType, typeMap, stack)).ToArray()))
            .ToList();
 
        var usable = candidates.Where(c => c.Bindings.All(b => b.Problem == null)).ToList();
        if (usable.Count == 0)
        {
            var closest = candidates
                .OrderByDescending(c => c.Bindings.Count(b => b.Problem == null))
                .ThenByDescending(c => c.Bindings.Length)
                .First();
 
            throw Refuse(sourceType, destType,
                $"no constructor of {destType.Name} can be satisfied; the closest ({Describe(closest.Constructor)}): " +
                string.Join("; ", closest.Bindings.Where(b => b.Problem != null).Select(b => b.Problem)) + ".");
        }
 
        var most = usable.Max(c => c.Bindings.Length);
        var best = usable.Where(c => c.Bindings.Length == most).ToList();
        if (best.Count > 1)
            throw Refuse(sourceType, destType,
                $"constructor selection for {destType.Name} is ambiguous: " + string.Join(" and ", best.Select(c => $"({Describe(c.Constructor)})")) +
                " can all be satisfied. Add ForCtorParam/MapFromExpression to make one the only candidate.");
 
        var chosen = best[0];
        if (chosen.Bindings.FirstOrDefault(b => b.Unsupported != null) is { } unsupported)
            throw Refuse(sourceType, destType, unsupported.Unsupported!);
 
        var bound = new HashSet<string>(chosen.Bindings.Where(b => b.BoundMember != null).Select(b => b.BoundMember!));
        return (Expression.New(chosen.Constructor, chosen.Bindings.Select(b => b.Build())), bound);
    }
 
    private static string Describe(ConstructorInfo constructor)
        => string.Join(", ", constructor.GetParameters().Select(p => $"{p.ParameterType.Name} {p.Name}"));
 
    // Mirrors the constructor binding of Map (ForCtorParam/ForMember, same-named source member, flattening,
    // declared default), producing an expression instead of a resolver.
    private ParameterBinding BindParameter(
        ParameterInfo parameter, Expression source, Type sourceType, Type destType, TypeMap typeMap, List<(Type, Type)> stack)
    {
        var name = parameter.Name ?? $"arg{parameter.Position}";
        var parameterType = parameter.ParameterType;
 
        var map = typeMap.ConstructorParamMaps.TryGetValue(name, out var explicitMap)
            ? explicitMap
            : FindMap(typeMap, name, StringComparison.OrdinalIgnoreCase);
 
        var boundMember = destType.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase))?.Name;
 
        var ignore = map?.Ignore == true;
        var custom = map?.CustomMapping != null || map?.CustomMappingWithContext != null;
 
        PropertyInfo[]? path = null;
        if (!ignore && !custom)
            path = ResolveSourcePath(sourceType, name, parameterType);
 
        if (!ignore && !custom && path == null && !parameter.HasDefaultValue)
            return new ParameterBinding { Problem = $"parameter '{name}' ({parameterType.Name}) has no matching source member, ForCtorParam/ForMember, or default value" };
 
        if (path != null && !IsCompatible(path[^1].PropertyType, parameterType))
            return new ParameterBinding
            {
                Problem = $"source member for parameter '{name}' is {path[^1].PropertyType.Name} but the parameter is {parameterType.Name}",
            };
 
        string? unsupported = null;
        if (map != null && !ignore)
        {
            if (map.Condition != null)
                unsupported = $"constructor parameter '{name}' has a Condition, a delegate the query provider cannot translate.";
            else if (map.NullSubstitute != null)
                unsupported = $"constructor parameter '{name}' has a NullSubstitute, which a projection does not support.";
            else if (custom && map.ProjectionExpression == null)
                unsupported = $"constructor parameter '{name}' is mapped with a MapFrom delegate, which the query provider cannot translate. Use MapFromExpression(s => ...) or ForCtorParam with MapFromExpression.";
        }
 
        Expression Build()
        {
            if (ignore)
                return DefaultFor(parameter);
 
            Expression value;
            if (custom)
                value = Inline(map!.ProjectionExpression!, source);
            else if (path != null)
                value = NullSafeChain(source, path, parameterType);
            else
                return DefaultFor(parameter);
 
            return ToParameter(value, parameterType, sourceType, destType, name, stack);
        }
 
        return new ParameterBinding { BoundMember = boundMember, Unsupported = unsupported, Build = Build };
    }
 
    private Expression ToParameter(Expression value, Type parameterType, Type sourceType, Type destType, string name, List<(Type, Type)> stack)
    {
        var sourceUnderlying = Nullable.GetUnderlyingType(value.Type) ?? value.Type;
        var parameterUnderlying = Nullable.GetUnderlyingType(parameterType) ?? parameterType;
 
        var direct = !CollectionHelper.IsCollectionType(value.Type) && !CollectionHelper.IsCollectionType(parameterType)
                     && parameterUnderlying.IsAssignableFrom(sourceUnderlying)
                     && !_typeMaps.ContainsKey((value.Type, parameterType));
 
        if (direct)
        {
            if (value.Type == parameterType)
                return value;
 
            // A null source for a non-nullable value parameter becomes default(T), as in Map.
            if (parameterType.IsValueType && Nullable.GetUnderlyingType(parameterType) == null && Nullable.GetUnderlyingType(value.Type) == parameterType)
                return Expression.Coalesce(value, Expression.Default(parameterType));
 
            return Expression.Convert(value, parameterType);
        }
 
        return BuildComplex(value, value.Type, parameterType, sourceType, destType, $"constructor parameter '{name}'", stack)
               ?? throw Refuse(sourceType, destType,
                   $"constructor parameter '{name}' is {parameterType.Name} but the source value is {value.Type.Name}, and a query cannot convert between them.");
    }
 
    private static Expression DefaultFor(ParameterInfo parameter)
    {
        var type = parameter.ParameterType;
        object? value = parameter.HasDefaultValue && parameter.DefaultValue is not DBNull && parameter.DefaultValue is not Missing
            ? parameter.DefaultValue
            : null;
 
        var underlying = Nullable.GetUnderlyingType(type) ?? type;
        if (value != null && underlying.IsEnum)
            value = Enum.ToObject(underlying, value);
 
        if (value == null && type.IsValueType && Nullable.GetUnderlyingType(type) == null)
            return Expression.Default(type);
 
        return Expression.Constant(value, type);
    }
 
    // Same-named source property (exact, then PascalCased, then ignoring case), else the flattening convention.
    private static PropertyInfo[]? ResolveSourcePath(Type sourceType, string parameterName, Type parameterType)
    {
        var pascal = char.ToUpperInvariant(parameterName[0]) + parameterName.Substring(1);
        var properties = sourceType.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.CanRead && p.GetIndexParameters().Length == 0)
            .ToList();
 
        var match = properties.FirstOrDefault(p => p.Name == parameterName)
                    ?? properties.FirstOrDefault(p => p.Name == pascal)
                    ?? properties.FirstOrDefault(p => string.Equals(p.Name, parameterName, StringComparison.OrdinalIgnoreCase));
 
        return match != null ? new[] { match } : Flattening.Resolve(sourceType, pascal, parameterType);
    }
 
    private bool IsCompatible(Type sourceType, Type parameterType)
    {
        if ((Nullable.GetUnderlyingType(parameterType) ?? parameterType).IsAssignableFrom(Nullable.GetUnderlyingType(sourceType) ?? sourceType))
            return true;
 
        if (_typeMaps.ContainsKey((sourceType, parameterType)))
            return true;
 
        if (CollectionHelper.IsCollectionType(sourceType) && CollectionHelper.IsCollectionType(parameterType))
        {
            var sourceItem = CollectionHelper.GetItemType(sourceType);
            var parameterItem = CollectionHelper.GetItemType(parameterType);
            return sourceItem != null && parameterItem != null
                   && (parameterItem.IsAssignableFrom(sourceItem) || _typeMaps.ContainsKey((sourceItem, parameterItem)));
        }
 
        return false;
    }
}
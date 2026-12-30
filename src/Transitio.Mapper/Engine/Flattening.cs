#nullable enable
using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Reflection;
 
namespace Transitio.Mapper;
 
/// <summary>
/// The flattening convention: a destination member that has no same-named source member is matched to
/// a nested source path by splitting its PascalCase name, e.g. <c>CustomerAddressCity</c> maps from
/// <c>source.Customer.Address.City</c>. Prefixes are tried longest first, each remainder must start at
/// an upper-case boundary, and the leaf must be a simple type compatible with the destination member.
/// </summary>
internal static class Flattening
{
    private const BindingFlags Flags = BindingFlags.Public | BindingFlags.Instance;
 
    public static bool IsSimpleType(Type type)
    {
        // Treat Nullable<T> the same as T (int?, DateTime?, Guid?) so nullable value-type members
        // are copied directly instead of being silently skipped.
        var t = Nullable.GetUnderlyingType(type) ?? type;
 
        return t.IsPrimitive
            || t.IsEnum
            || t == typeof(string)
            || t == typeof(DateTime)
            || t == typeof(decimal)
            || t == typeof(Guid);
    }
 
    // Resolution is pure reflection over fixed types, and runs on hot paths (ignore-null checks and
    // NullSubstitute on every Map call), so memoize it - including the "doesn't flatten" answer.
    private static readonly ConcurrentDictionary<(Type, string, Type), PropertyInfo[]?> Cache = new();
 
    /// <summary>Returns the property path to read, or <c>null</c> when the name doesn't flatten onto <paramref name="sourceType"/>.</summary>
    public static PropertyInfo[]? Resolve(Type sourceType, string destinationName, Type destinationType)
        => Cache.GetOrAdd((sourceType, destinationName, destinationType), key => ResolveUncached(key.Item1, key.Item2, key.Item3));
 
    private static PropertyInfo[]? ResolveUncached(Type sourceType, string destinationName, Type destinationType)
    {
        var path = ResolveFrom(sourceType, destinationName);
        if (path == null)
            return null;
 
        var leaf = path[^1].PropertyType;
        if (!IsSimpleType(leaf))
            return null;
 
        // Same underlying type; a nullable source can't feed a non-nullable destination (nothing to write for null).
        if ((Nullable.GetUnderlyingType(leaf) ?? leaf) != (Nullable.GetUnderlyingType(destinationType) ?? destinationType))
            return null;
        if (Nullable.GetUnderlyingType(leaf) != null && Nullable.GetUnderlyingType(destinationType) == null)
            return null;
 
        return path;
    }
 
    private static PropertyInfo[]? ResolveFrom(Type type, string remaining)
    {
        var exact = type.GetProperty(remaining, Flags);
        if (exact != null && exact.CanRead && exact.GetIndexParameters().Length == 0)
            return new[] { exact };
 
        var candidates = type.GetProperties(Flags)
            .Where(p => p.CanRead
                        && p.GetIndexParameters().Length == 0
                        && !p.PropertyType.IsValueType          // intermediates are objects, never structs/primitives
                        && p.PropertyType != typeof(string)
                        && remaining.Length > p.Name.Length
                        && remaining.StartsWith(p.Name, StringComparison.Ordinal)
                        && char.IsUpper(remaining[p.Name.Length]))
            .OrderByDescending(p => p.Name.Length);
 
        foreach (var prop in candidates)
        {
            var rest = ResolveFrom(prop.PropertyType, remaining.Substring(prop.Name.Length));
            if (rest != null)
                return new[] { prop }.Concat(rest).ToArray();
        }
 
        return null;
    }
 
    /// <summary>Reads the value at the end of <paramref name="path"/>; <c>null</c> if the leaf or any intermediate is null.</summary>
    public static object? Read(object source, PropertyInfo[] path)
    {
        object? current = source;
        foreach (var prop in path)
        {
            if (current == null)
                return null;
            current = prop.GetValue(current);
        }
        return current;
    }
}
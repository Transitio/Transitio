#nullable enable
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
 
namespace Transitio.Mapper;
 
/// <summary>Collection shape handling shared by property-level and top-level collection mapping.</summary>
internal static class CollectionHelper
{
    public static bool IsCollectionType(Type type)
        => type != typeof(string) && typeof(IEnumerable).IsAssignableFrom(type);
 
    /// <summary>The element type from <c>IEnumerable&lt;T&gt;</c> (arrays included), or <c>null</c> if not generic-enumerable.</summary>
    public static Type? GetItemType(Type type)
    {
        if (type.IsArray)
            return type.GetElementType();
 
        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IEnumerable<>))
            return type.GetGenericArguments()[0];
 
        return type.GetInterfaces()
            .FirstOrDefault(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IEnumerable<>))
            ?.GetGenericArguments()[0];
    }
 
    // Dictionaries enumerate KeyValuePair<,>; mapping them is a separate feature, so they are never
    // treated as element collections here.
    public static bool IsDictionary(Type type)
        => typeof(IDictionary).IsAssignableFrom(type)
           || type.GetInterfaces().Append(type).Any(i => i.IsGenericType &&
                (i.GetGenericTypeDefinition() == typeof(IDictionary<,>) ||
                 i.GetGenericTypeDefinition() == typeof(IReadOnlyDictionary<,>)));
 
    public static IList NewList(Type itemType)
        => (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(itemType))!;
 
    /// <summary>
    /// Builds the destination collection of <paramref name="destType"/> from the already mapped
    /// <paramref name="items"/>: arrays, anything a <c>List&lt;T&gt;</c> can be assigned to
    /// (<c>IList</c>, <c>IEnumerable</c>, <c>IReadOnlyList</c>, ...), sets, and concrete collections with a
    /// parameterless constructor. Returns <c>null</c> for a destination shape that isn't supported.
    /// </summary>
    public static object? Build(Type destType, Type destItemType, IList items)
    {
        if (destType.IsArray)
        {
            var array = Array.CreateInstance(destItemType, items.Count);
            items.CopyTo(array, 0);
            return array;
        }
 
        if (destType.IsAssignableFrom(items.GetType()))
            return items;
 
        if (destType.IsInterface)
        {
            if (destType.IsGenericType)
            {
                var def = destType.GetGenericTypeDefinition();
                if (def == typeof(ISet<>) || def.FullName == "System.Collections.Generic.IReadOnlySet`1")
                    return Fill(typeof(HashSet<>).MakeGenericType(destItemType), destItemType, items);
            }
            return null;
        }
 
        if (destType.IsAbstract || destType.GetConstructor(Type.EmptyTypes) == null)
            return null;
 
        return Fill(destType, destItemType, items);
    }
 
    private static object? Fill(Type concreteType, Type itemType, IList items)
    {
        var instance = Activator.CreateInstance(concreteType)!;
 
        if (instance is IList list && !list.IsFixedSize)
        {
            foreach (var item in items)
                list.Add(item);
            return instance;
        }
 
        var collectionInterface = typeof(ICollection<>).MakeGenericType(itemType);
        if (collectionInterface.IsInstanceOfType(instance))
        {
            var add = collectionInterface.GetMethod("Add")!;
            foreach (var item in items)
                add.Invoke(instance, new[] { item });
            return instance;
        }
 
        return null;
    }
}
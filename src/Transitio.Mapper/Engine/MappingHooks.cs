#nullable enable
using System;
using System.Collections.Generic;
 
namespace Transitio.Mapper;
 
/// <summary>Runs <c>BeforeMap</c>/<c>AfterMap</c> hooks, base (<c>Include</c>d) maps first.</summary>
internal static class MappingHooks
{
    public static bool Any(Dictionary<(Type, Type), TypeMap> typeMaps, TypeMap typeMap, bool before)
    {
        if ((before ? typeMap.BeforeMapActions : typeMap.AfterMapActions).Count > 0)
            return true;
 
        foreach (var key in typeMap.IncludedMaps)
        {
            if (typeMaps.TryGetValue(key, out var baseMap) && Any(typeMaps, baseMap, before))
                return true;
        }
 
        return false;
    }
 
    public static void Run(
        Dictionary<(Type, Type), TypeMap> typeMaps, TypeMap typeMap, bool before,
        object source, object destination, IMappingContext context)
    {
        foreach (var key in typeMap.IncludedMaps)
        {
            if (typeMaps.TryGetValue(key, out var baseMap))
                Run(typeMaps, baseMap, before, source, destination, context);
        }
 
        foreach (var hook in before ? typeMap.BeforeMapActions : typeMap.AfterMapActions)
            hook(source, destination, context);
    }
}
#nullable enable
using System;
using System.Collections.Generic;
 
namespace Transitio.Mapper;
 
/// <summary>
/// Represents the context for a mapping operation.
/// Tracks object references for cycle detection and provides mapper access for recursive mapping.
/// </summary>
public class MappingContext : IMappingContext
{
    /// <summary>
    /// Gets the mapper instance that can be used for recursive mapping operations.
    /// Initialized by TransitioMapper when the mapping context is created.
    /// </summary>
    public IMapper? Mapper { get; set; }
 
    /// <summary>
    /// Gets the custom items dictionary for storing arbitrary context-specific data.
    /// </summary>
    public Dictionary<string, object> Items { get; } = new();
 
    /// <summary>
    /// Gets the object cache used for cycle detection during nested object mapping.
    /// Uses reference equality to identify circular references.
    /// </summary>
    public Dictionary<object, object> ObjectCache { get; } = new(new ReferenceEqualityComparer());
 
    // The cycle cache proper: one result per (source reference, destination type), so a source mapped to several
    // destination types (a cycle alternating between types, a constructor argument taken from the source itself)
    // keeps each result. ObjectCache is still written for callers that read it.
    private readonly Dictionary<(object Source, Type Destination), object> _mapped = new(new MappedKeyComparer());
 
    // The result already mapped for exactly this destination type.
    internal bool TryGetMappedExact(object source, Type destinationType, out object result)
        => _mapped.TryGetValue((source, destinationType), out result!);
 
    // Exact first, then any result recorded for the source that is assignable to the requested type: a back-reference
    // declared as a base class or interface receives the parent being built (as it did with a source-only cache).
    internal bool TryGetMapped(object source, Type destinationType, out object result)
        => TryGetMappedExact(source, destinationType, out result)
           || (ObjectCache.TryGetValue(source, out result!) && destinationType.IsInstanceOfType(result));
 
    internal void SetMapped(object source, Type destinationType, object result)
    {
        _mapped[(source, destinationType)] = result;
        ObjectCache[source] = result;
    }
 
    private sealed class MappedKeyComparer : IEqualityComparer<(object Source, Type Destination)>
    {
        public bool Equals((object Source, Type Destination) x, (object Source, Type Destination) y)
            => ReferenceEquals(x.Source, y.Source) && x.Destination == y.Destination;
 
        public int GetHashCode((object Source, Type Destination) key)
            => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(key.Source) * 31 + key.Destination.GetHashCode();
    }
 
    /// <summary>
    /// Gets the list of mapping definitions available in this context.
    /// </summary>
    public List<IMappingDefinition>? Mappings { get; set; }
 
    // (source instance, destination type) pairs whose constructor arguments are being mapped right now. A
    // cycle that runs through constructor parameters re-enters the same pair before any instance exists.
    internal HashSet<(object Source, Type Destination)>? Constructing { get; set; }
}
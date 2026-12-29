#nullable enable
using System;
using Transitio.Mapper;
 
/// <summary>
/// Stores property-level mapping configuration for a specific destination property.
/// Supports custom mapping functions, conditional mapping, property ignoring, and context-aware mapping.
/// </summary>
public class PropertyMap
{
    public string DestinationProperty { get; set; } = string.Empty;
 
    public bool Ignore { get; set; }
 
    /// <summary>
    /// Simple custom mapping function without context access (backward compatible).
    /// </summary>
    public Func<object, object>? CustomMapping { get; set; }
 
    /// <summary>
    /// Context-aware custom mapping function that has access to the mapping context and mapper.
    /// Used when recursive mapping or context data is needed.
    /// </summary>
    public Func<object, IMappingContext, object>? CustomMappingWithContext { get; set; }
 
    /// <summary>
    /// The expression form of a custom mapping (<c>MapFromExpression</c>), used to build query projections.
    /// <see cref="CustomMapping"/> holds its compiled form so <c>Map</c> behaves exactly as with <c>MapFrom</c>.
    /// </summary>
    public System.Linq.Expressions.LambdaExpression? ProjectionExpression { get; set; }
 
    public Func<object, bool>? Condition { get; set; }
 
    /// <summary>
    /// Produces the value written to the destination when the source value (or the custom mapping's
    /// result) is <c>null</c>. Called once per mapping so a factory can return a fresh instance.
    /// </summary>
    public Func<object>? NullSubstitute { get; set; }
}
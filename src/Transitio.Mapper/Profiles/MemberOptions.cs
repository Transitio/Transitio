using System;
using Transitio.Mapper;
 
/// <summary>
/// Configuration options for mapping individual members within a ForMember call.
/// Supports property-level mapping customization including custom mapping functions,
/// conditional mapping, and property ignoring.
/// </summary>
public class MemberOptions<TSource>
{
    private readonly PropertyMap _propertyMap;
 
    public MemberOptions(PropertyMap propertyMap)
    {
        _propertyMap = propertyMap;
    }
 
    /// <summary>
    /// Specifies a custom mapping function for this property.
    /// Legacy overload for backward compatibility - source value only.
    /// </summary>
    /// <param name="mapFunc">Function that maps from source value to destination value</param>
    public void MapFrom(Func<TSource, object> mapFunc)
    {
        _propertyMap.CustomMapping = src => mapFunc((TSource)src);
        _propertyMap.CustomMappingWithContext = null;  // Clear context-aware version
        _propertyMap.ProjectionExpression = null;
    }
 
    /// <summary>
    /// Like <c>MapFrom</c>, but takes an expression tree, so the same definition drives both <c>Map</c> (it is
    /// compiled and used as the custom mapping) and <c>ProjectTo</c> (it is inlined into the query). It is a separate
    /// method because a delegate cannot be translated by a query provider, and an expression overload named
    /// <c>MapFrom</c> would break existing lambdas that use <c>?.</c>. Keep the expression to what the query
    /// provider can translate.
    /// </summary>
    public void MapFromExpression<TMember>(System.Linq.Expressions.Expression<Func<TSource, TMember>> expression)
    {
        if (expression == null)
            throw new ArgumentNullException(nameof(expression));
 
        var compiled = expression.Compile();
        _propertyMap.CustomMapping = src => compiled((TSource)src)!;
        _propertyMap.CustomMappingWithContext = null;
        _propertyMap.ProjectionExpression = expression;
    }
 
    /// <summary>
    /// Specifies a custom mapping function for this property with access to the mapping context.
    /// Allows recursive mapping and access to the mapper instance.
    /// </summary>
    /// <param name="mapFunc">Function that maps from source value and context to destination value</param>
    public void MapFrom(Func<TSource, IMappingContext, object> mapFunc)
    {
        _propertyMap.CustomMappingWithContext = (src, ctx) => mapFunc((TSource)src, ctx);
        _propertyMap.CustomMapping = null;  // Clear simple version
        _propertyMap.ProjectionExpression = null;
    }
 
    /// <summary>
    /// Marks this property to be ignored during mapping.
    /// The property will retain its default value.
    /// </summary>
    public void Ignore()
    {
        _propertyMap.Ignore = true;
    }
 
    /// <summary>
    /// Specifies a condition that determines whether this property should be mapped.
    /// If the condition evaluates to false, the property retains its default value.
    /// </summary>
    /// <param name="condition">Predicate that returns true if the property should be mapped</param>
    public void Condition(Func<TSource, bool> condition)
    {
        _propertyMap.Condition = src => condition((TSource)src);
    }
 
    /// <summary>
    /// Writes <paramref name="value"/> to the destination member when the source value (or the
    /// <c>MapFrom</c> result) is <c>null</c>. The same instance is shared by every mapping; for a
    /// mutable value such as a collection use <see cref="NullSubstituteWith"/> instead.
    /// </summary>
    public void NullSubstitute(object value)
    {
        if (value == null)
            throw new ArgumentNullException(nameof(value));
        _propertyMap.NullSubstitute = () => value;
    }
 
    /// <summary>
    /// Like <see cref="NullSubstitute"/>, but builds the value per mapping, e.g.
    /// <c>NullSubstituteWith(() =&gt; new List&lt;string&gt;())</c> turns a null source collection into a
    /// fresh empty one.
    /// </summary>
    public void NullSubstituteWith(Func<object> factory)
    {
        if (factory == null)
            throw new ArgumentNullException(nameof(factory));
        _propertyMap.NullSubstitute = factory;
    }
}
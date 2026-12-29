using System;
using System.Linq.Expressions;
 
namespace Transitio.Mapper;
 
/// <summary>
/// Implemented by mappers that can turn a configured map into an expression tree for query providers
/// (see <see cref="ProjectionExtensions.ProjectTo{TDestination}"/>). The built-in mapper implements it.
/// </summary>
public interface IProjectionMapper
{
    /// <summary>
    /// Builds (and caches) the <c>source =&gt; new Destination { ... }</c> expression for the configured map.
    /// Throws <see cref="InvalidOperationException"/> naming the map and member when part of the map cannot be
    /// expressed as a query (a delegate <c>MapFrom</c>, <c>Condition</c>, <c>NullSubstitute</c>, hooks, a converter, ...).
    /// </summary>
    Expression<Func<TSource, TDestination>> GetProjection<TSource, TDestination>();
 
    /// <summary>Non-generic form of <see cref="GetProjection{TSource, TDestination}"/>.</summary>
    LambdaExpression GetProjection(Type sourceType, Type destinationType);
}
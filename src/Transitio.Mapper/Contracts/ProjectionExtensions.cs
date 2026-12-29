using System;
using System.Linq;
using System.Linq.Expressions;
 
namespace Transitio.Mapper;
 
/// <summary>Query projection: runs a configured map inside the query instead of after it.</summary>
public static class ProjectionExtensions
{
    /// <summary>
    /// Projects the query onto <typeparamref name="TDestination"/> using the configured map, as a single
    /// <c>Select(x =&gt; new Destination { ... })</c>, so a query provider (EF Core, ...) fetches only the columns the
    /// destination needs. See <c>docs/mapping-features.md</c> for what a projection supports.
    /// </summary>
    /// <param name="source">The query; its element type is the map's source type.</param>
    /// <param name="mapper">The mapper that holds the map. It must implement <see cref="IProjectionMapper"/>
    /// (the built-in mapper does; a decorator around it does not).</param>
    public static IQueryable<TDestination> ProjectTo<TDestination>(this IQueryable source, IMapper mapper)
    {
        if (source == null)
            throw new ArgumentNullException(nameof(source));
        if (mapper == null)
            throw new ArgumentNullException(nameof(mapper));
 
        if (mapper is not IProjectionMapper projector)
            throw new NotSupportedException(
                $"{mapper.GetType()} does not support query projection. Use the mapper built by TransitioMapperConfiguration.BuildMapper().");
 
        var projection = projector.GetProjection(source.ElementType, typeof(TDestination));
 
        var select = Expression.Call(
            typeof(Queryable),
            nameof(Queryable.Select),
            new[] { source.ElementType, typeof(TDestination) },
            source.Expression,
            Expression.Quote(projection));
 
        return source.Provider.CreateQuery<TDestination>(select);
    }
}
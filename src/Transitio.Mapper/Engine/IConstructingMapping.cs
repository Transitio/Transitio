#nullable enable
using System.Collections.Generic;
 
namespace Transitio.Mapper;
 
/// <summary>
/// Implemented by mapping definitions that create the destination through a constructor (no parameterless
/// constructor, or <c>ConstructUsing</c>). The mapper builds the instance first, then maps the members the
/// constructor did not bind.
/// </summary>
internal interface IConstructingMapping
{
    /// <summary>True when the destination is created by <see cref="Construct"/> rather than <c>new T()</c>.</summary>
    bool UsesConstructor { get; }
 
    /// <summary>Destination members already filled by the constructor; they are skipped afterwards.</summary>
    IReadOnlySet<string> BoundMembers { get; }
 
    /// <summary>Creates the destination instance (resolving constructor arguments from <paramref name="source"/>).</summary>
    object Construct(object source, MappingContext context);
 
    /// <summary>Maps every member the constructor did not bind onto <paramref name="destination"/>.</summary>
    void MapRemaining(object source, object destination, MappingContext context);
 
    /// <summary>Resolves the constructor, collecting problems instead of throwing; returns the bound members.</summary>
    IReadOnlySet<string> Validate(List<string> errors);
}
#nullable enable
using System;
using System.Collections.Generic;
 
namespace Transitio.Mapper;
 
/// <summary>
/// How a destination type is constructed: the chosen constructor, one resolver per parameter, the
/// destination members the constructor binds (they are not assigned again afterwards) and the compiled
/// invoker. Built once per map and cached.
/// </summary>
internal sealed class ConstructorPlan
{
    public ConstructorPlan(
        Func<object, MappingContext, object?>[] arguments,
        IReadOnlySet<string> boundMembers,
        Func<object?[], object> invoke)
    {
        Arguments = arguments;
        BoundMembers = boundMembers;
        Invoke = invoke;
    }
 
    public Func<object, MappingContext, object?>[] Arguments { get; }
 
    /// <summary>Destination property names that a constructor parameter fills (matched ignoring case).</summary>
    public IReadOnlySet<string> BoundMembers { get; }
 
    public Func<object?[], object> Invoke { get; }
}
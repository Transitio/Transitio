using System.Runtime.CompilerServices;
 
namespace Transitio.Validation;
 
/// <summary>
/// Tracks which (validator, instance) pairs are currently being validated on this thread, so
/// <c>SetValidator</c> can't recurse forever over a cyclic object graph. Validation is synchronous,
/// so a thread-static set is exact; entries live only for the duration of the nested call.
/// </summary>
internal static class ValidationCycleGuard
{
    [ThreadStatic] private static HashSet<(object, object)>? _active;
 
    private static readonly IEqualityComparer<(object, object)> Comparer = new ReferenceComparer();
 
    /// <summary>Returns <c>false</c> if this validator is already validating this instance up the call chain.</summary>
    public static bool TryEnter(object validator, object instance)
    {
        // Value types are copied on each access and can't form a cycle.
        if (instance is ValueType)
            return true;
 
        _active ??= new HashSet<(object, object)>(Comparer);
        return _active.Add((validator, instance));
    }
 
    public static void Exit(object validator, object instance)
    {
        if (instance is not ValueType)
            _active?.Remove((validator, instance));
    }
 
    private sealed class ReferenceComparer : IEqualityComparer<(object, object)>
    {
        public bool Equals((object, object) x, (object, object) y)
            => ReferenceEquals(x.Item1, y.Item1) && ReferenceEquals(x.Item2, y.Item2);
 
        public int GetHashCode((object, object) obj)
            => HashCode.Combine(RuntimeHelpers.GetHashCode(obj.Item1), RuntimeHelpers.GetHashCode(obj.Item2));
    }
}
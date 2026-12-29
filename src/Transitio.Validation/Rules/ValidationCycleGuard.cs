using System.Runtime.CompilerServices;
 
namespace Transitio.Validation;
 
/// <summary>
/// Tracks which (validator, instance) pairs are currently being validated up the call chain, so
/// <c>SetValidator</c> can't recurse forever over a cyclic object graph. The chain is an immutable linked
/// list held in an <see cref="AsyncLocal{T}"/>, so it follows the logical call chain across <c>await</c>s and
/// is exact for both <c>Validate</c> and <c>ValidateAsync</c>; concurrent validations of the same instance
/// (siblings, not nested) each see only their own ancestors.
/// </summary>
internal static class ValidationCycleGuard
{
    private static readonly AsyncLocal<Node?> Current = new();
 
    /// <summary>Marks an entry that was not recorded (value types can't form a cycle); <see cref="Exit"/> ignores it.</summary>
    private static readonly Node NotTracked = new(null!, null!, null);
 
    /// <summary>
    /// Returns a token to pass to <see cref="Exit"/>, or <c>null</c> if this validator is already
    /// validating this instance up the call chain.
    /// </summary>
    public static object? TryEnter(object validator, object instance)
    {
        if (instance is ValueType)
            return NotTracked;
 
        var head = Current.Value;
        for (var node = head; node != null; node = node.Parent)
        {
            // An inactive node belongs to a validation that already finished. Background work started from a rule
            // keeps the chain it captured, so without this flag a later, unrelated validation of the same instance
            // would look like a cycle and silently report "valid".
            if (node.Active && ReferenceEquals(node.Validator, validator) && ReferenceEquals(node.Instance, instance))
                return null;
        }
 
        var entry = new Node(validator, instance, head);
        Current.Value = entry;
        return entry;
    }
 
    public static void Exit(object token)
    {
        if (token is Node node && !ReferenceEquals(node, NotTracked))
        {
            node.Active = false;
            Current.Value = node.Parent;
        }
    }
 
    private sealed class Node
    {
        public Node(object validator, object instance, Node? parent)
        {
            Validator = validator;
            Instance = instance;
            Parent = parent;
        }
 
        public object Validator { get; }
        public object Instance { get; }
        public Node? Parent { get; }
        public volatile bool Active = true;
    }
}
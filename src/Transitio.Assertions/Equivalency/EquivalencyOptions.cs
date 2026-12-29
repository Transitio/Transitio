using System.Linq.Expressions;
 
namespace Transitio.Assertions;
 
/// <summary>
/// Options for <c>BeEquivalentTo</c>: which members to skip and how strictly to compare.
/// <code>
/// actual.Should().BeEquivalentTo(expected, o => o.Excluding("Id").Excluding("Lines[].Id").WithStrictOrdering());
/// </code>
/// Paths are dotted member names relative to the compared object; <c>[]</c> stands for "every element"
/// (<c>Lines[].Id</c>). For a collection compared with the options overload, paths are relative to an element.
/// </summary>
public sealed class EquivalencyOptions
{
    internal HashSet<string> ExcludedPaths { get; } = new(StringComparer.Ordinal);
 
    internal bool StrictOrdering { get; private set; }
 
    internal StringComparison StringComparison { get; private set; } = StringComparison.Ordinal;
 
    internal int MaxDepth { get; private set; } = 10;
 
    /// <summary>Skips the member at <paramref name="path"/> (for example <c>Address.City</c> or <c>Lines[].Id</c>).</summary>
    public EquivalencyOptions Excluding(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            throw new ArgumentException("The path must not be empty.", nameof(path));
 
        ExcludedPaths.Add(path.Trim());
        return this;
    }
 
    /// <summary>Skips the member selected by <paramref name="selector"/> (a chain of member accesses such as <c>x =&gt; x.Address.City</c>).</summary>
    public EquivalencyOptions Excluding<T>(Expression<Func<T, object?>> selector)
    {
        if (selector == null)
            throw new ArgumentNullException(nameof(selector));
 
        var names = new List<string>();
        var current = selector.Body;
        while (true)
        {
            if (current is UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked } unary)
                current = unary.Operand;
            else if (current is MemberExpression member)
            {
                // x => x.Date!.Value on a Nullable<T> is the member itself.
                if (!(member.Member.Name == "Value" && member.Expression != null && Nullable.GetUnderlyingType(member.Expression.Type) != null))
                    names.Add(member.Member.Name);
                current = member.Expression!;
            }
            else if (current is ParameterExpression)
                break;
            else
                throw new ArgumentException(
                    "The selector must be a chain of member accesses such as x => x.Address.City; use Excluding(\"Lines[].Id\") for collection elements.",
                    nameof(selector));
        }
 
        names.Reverse();
        return Excluding(string.Join(".", names));
    }
 
    /// <summary>Compares collections element by element in order. The default ignores order.</summary>
    public EquivalencyOptions WithStrictOrdering()
    {
        StrictOrdering = true;
        return this;
    }
 
    /// <summary>Sets how strings are compared (default <see cref="StringComparison.Ordinal"/>).</summary>
    public EquivalencyOptions UsingStringComparison(StringComparison comparison)
    {
        StringComparison = comparison;
        return this;
    }
 
    /// <summary>Sets how many levels of nesting are compared before a difference is reported (default 10).</summary>
    public EquivalencyOptions WithMaxDepth(int maxDepth)
    {
        if (maxDepth < 1)
            throw new ArgumentOutOfRangeException(nameof(maxDepth), "The maximum depth must be at least 1.");
 
        MaxDepth = maxDepth;
        return this;
    }
}
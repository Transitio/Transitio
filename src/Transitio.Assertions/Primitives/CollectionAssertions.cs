namespace Transitio.Assertions;
 
/// <summary>
/// Assertions for sequences (<see cref="IEnumerable{T}"/>). The source is enumerated once on
/// construction, so lazy queries and single-pass iterators are safe to assert on.
/// <code>
/// orders.Should().NotBeEmpty().And.HaveCount(3);
/// names.Should().Contain("Ada").And.OnlyContain(n =&gt; n.Length &gt; 0);
/// result.Should().BeEquivalentTo(new[] { 3, 2, 1 });
/// </code>
/// </summary>
/// <typeparam name="T">The element type.</typeparam>
public class CollectionAssertions<T> : AssertionsBase<IEnumerable<T>?, CollectionAssertions<T>>
{
    private readonly IReadOnlyList<T>? _items;
 
    /// <summary>Creates the assertion, materialising <paramref name="subject"/> once.</summary>
    public CollectionAssertions(IEnumerable<T>? subject)
        : base(subject)
    {
        _items = subject?.ToList();
    }
 
    /// <summary>Asserts the collection is non-null and contains no elements.</summary>
    public AndConstraint<CollectionAssertions<T>> BeEmpty(string because = "", params object[] becauseArgs)
    {
        Guard(_items is { Count: 0 },
            $"Expected collection to be empty{Reason(because, becauseArgs)}, but found {Formatter.Format(_items)}.");
        return Continue;
    }
 
    /// <summary>Asserts the collection is non-null and contains at least one element.</summary>
    public AndConstraint<CollectionAssertions<T>> NotBeEmpty(string because = "", params object[] becauseArgs)
    {
        Guard(_items is { Count: > 0 },
            $"Expected collection not to be empty{Reason(because, becauseArgs)}, but it was.");
        return Continue;
    }
 
    /// <summary>Asserts the collection has exactly <paramref name="expected"/> elements.</summary>
    public AndConstraint<CollectionAssertions<T>> HaveCount(int expected, string because = "", params object[] becauseArgs)
    {
        Guard(_items is not null && _items.Count == expected,
            $"Expected collection to have {expected} item(s){Reason(because, becauseArgs)}, but found {Formatter.Format(_items?.Count)}.");
        return Continue;
    }
 
    /// <summary>Asserts the collection has more than <paramref name="expected"/> elements.</summary>
    public AndConstraint<CollectionAssertions<T>> HaveCountGreaterThan(int expected, string because = "", params object[] becauseArgs)
    {
        Guard(_items is not null && _items.Count > expected,
            $"Expected collection to have more than {expected} item(s){Reason(because, becauseArgs)}, but found {Formatter.Format(_items?.Count)}.");
        return Continue;
    }
 
    /// <summary>Asserts the collection has fewer than <paramref name="expected"/> elements.</summary>
    public AndConstraint<CollectionAssertions<T>> HaveCountLessThan(int expected, string because = "", params object[] becauseArgs)
    {
        Guard(_items is not null && _items.Count < expected,
            $"Expected collection to have fewer than {expected} item(s){Reason(because, becauseArgs)}, but found {Formatter.Format(_items?.Count)}.");
        return Continue;
    }
 
    /// <summary>Asserts the collection contains <paramref name="expected"/> (default equality).</summary>
    public AndConstraint<CollectionAssertions<T>> Contain(T expected, string because = "", params object[] becauseArgs)
    {
        Guard(_items is not null && _items.Contains(expected),
            $"Expected collection {Formatter.Format(_items)} to contain {Formatter.Format(expected)}{Reason(because, becauseArgs)}, but it did not.");
        return Continue;
    }
 
    /// <summary>Asserts the collection contains at least one element matching <paramref name="predicate"/>.</summary>
    public AndConstraint<CollectionAssertions<T>> Contain(Func<T, bool> predicate, string because = "", params object[] becauseArgs)
    {
        if (predicate == null)
            throw new ArgumentNullException(nameof(predicate));
 
        Guard(_items is not null && _items.Any(predicate),
            $"Expected collection {Formatter.Format(_items)} to contain a matching item{Reason(because, becauseArgs)}, but none did.");
        return Continue;
    }
 
    /// <summary>Asserts the collection does not contain <paramref name="unexpected"/> (default equality).</summary>
    public AndConstraint<CollectionAssertions<T>> NotContain(T unexpected, string because = "", params object[] becauseArgs)
    {
        Guard(_items is null || !_items.Contains(unexpected),
            $"Expected collection {Formatter.Format(_items)} not to contain {Formatter.Format(unexpected)}{Reason(because, becauseArgs)}, but it did.");
        return Continue;
    }
 
    /// <summary>Asserts the collection contains exactly one element.</summary>
    public AndConstraint<CollectionAssertions<T>> ContainSingle(string because = "", params object[] becauseArgs)
    {
        Guard(_items is { Count: 1 },
            $"Expected collection to contain a single item{Reason(because, becauseArgs)}, but found {Formatter.Format(_items?.Count)}.");
        return Continue;
    }
 
    /// <summary>Asserts the collection is non-empty and every element matches <paramref name="predicate"/>.</summary>
    public AndConstraint<CollectionAssertions<T>> OnlyContain(Func<T, bool> predicate, string because = "", params object[] becauseArgs)
    {
        if (predicate == null)
            throw new ArgumentNullException(nameof(predicate));
 
        Guard(_items is { Count: > 0 } && _items.All(predicate),
            $"Expected collection {Formatter.Format(_items)} to be non-empty and contain only matching items{Reason(because, becauseArgs)}, but it did not.");
        return Continue;
    }
 
    /// <summary>
    /// Asserts the collection has the same elements as <paramref name="expected"/> regardless of
    /// order (a multiset comparison using default equality).
    /// </summary>
    public AndConstraint<CollectionAssertions<T>> BeEquivalentTo(IEnumerable<T> expected, string because = "", params object[] becauseArgs)
    {
        if (expected == null)
            throw new ArgumentNullException(nameof(expected));
 
        var expectedList = expected.ToList();
        Guard(_items is not null && IsEquivalent(_items, expectedList),
            $"Expected collection {Formatter.Format(_items)} to be equivalent to {Formatter.Format(expectedList)}{Reason(because, becauseArgs)}, but it was not.");
        return Continue;
    }
 
    /// <summary>
    /// Asserts the collection is non-null and sorted ascending (equal neighbours are allowed) by the default comparer.
    /// Strings are compared ordinally, independent of the current culture; pass <see cref="StringComparer.CurrentCulture"/> to change that.
    /// </summary>
    public AndConstraint<CollectionAssertions<T>> BeInAscendingOrder(string because = "", params object[] becauseArgs)
        => BeInOrder(x => x, null, descending: false, because, becauseArgs);
 
    /// <summary>Asserts the collection is non-null and sorted ascending according to <paramref name="comparer"/>.</summary>
    public AndConstraint<CollectionAssertions<T>> BeInAscendingOrder(IComparer<T> comparer, string because = "", params object[] becauseArgs)
        => BeInOrder(x => x, comparer ?? throw new ArgumentNullException(nameof(comparer)), descending: false, because, becauseArgs);
 
    /// <summary>Asserts the collection is sorted ascending by the key returned from <paramref name="keySelector"/>.</summary>
    public AndConstraint<CollectionAssertions<T>> BeInAscendingOrder<TKey>(Func<T, TKey> keySelector, string because = "", params object[] becauseArgs)
        => BeInOrder(keySelector ?? throw new ArgumentNullException(nameof(keySelector)), null, descending: false, because, becauseArgs);
 
    /// <summary>Asserts the collection is non-null and sorted descending (equal neighbours are allowed) by the default comparer.</summary>
    public AndConstraint<CollectionAssertions<T>> BeInDescendingOrder(string because = "", params object[] becauseArgs)
        => BeInOrder(x => x, null, descending: true, because, becauseArgs);
 
    /// <summary>Asserts the collection is non-null and sorted descending according to <paramref name="comparer"/>.</summary>
    public AndConstraint<CollectionAssertions<T>> BeInDescendingOrder(IComparer<T> comparer, string because = "", params object[] becauseArgs)
        => BeInOrder(x => x, comparer ?? throw new ArgumentNullException(nameof(comparer)), descending: true, because, becauseArgs);
 
    /// <summary>Asserts the collection is sorted descending by the key returned from <paramref name="keySelector"/>.</summary>
    public AndConstraint<CollectionAssertions<T>> BeInDescendingOrder<TKey>(Func<T, TKey> keySelector, string because = "", params object[] becauseArgs)
        => BeInOrder(keySelector ?? throw new ArgumentNullException(nameof(keySelector)), null, descending: true, because, becauseArgs);
 
    /// <summary>
    /// Asserts every element of the collection is also in <paramref name="superset"/> (default equality;
    /// duplicates in the subject are fine, and an empty collection is a subset of anything).
    /// </summary>
    public AndConstraint<CollectionAssertions<T>> BeSubsetOf(IEnumerable<T> superset, string because = "", params object[] becauseArgs)
    {
        if (superset == null)
            throw new ArgumentNullException(nameof(superset));
 
        if (_items is null)
            throw Failure($"Expected collection to be a subset{Reason(because, becauseArgs)}, but it was <null>.");
 
        var allowed = superset.ToList();
        var extra = _items?.Where(item => !allowed.Contains(item)).ToList();
        Guard(extra is { Count: 0 },
            $"Expected collection {Formatter.Format(_items)} to be a subset of {Formatter.Format(allowed)}{Reason(because, becauseArgs)}, but {Formatter.Format(extra)} {(extra is { Count: 1 } ? "is" : "are")} not in it.");
        return Continue;
    }
 
    /// <summary>Asserts the collection contains every element of <paramref name="subset"/> (default equality).</summary>
    public AndConstraint<CollectionAssertions<T>> BeSupersetOf(IEnumerable<T> subset, string because = "", params object[] becauseArgs)
    {
        if (subset == null)
            throw new ArgumentNullException(nameof(subset));
 
        if (_items is null)
            throw Failure($"Expected collection to be a superset{Reason(because, becauseArgs)}, but it was <null>.");
 
        var required = subset.ToList();
        var missing = _items is null ? null : required.Where(item => !_items.Contains(item)).ToList();
        Guard(missing is { Count: 0 },
            $"Expected collection {Formatter.Format(_items)} to be a superset of {Formatter.Format(required)}{Reason(because, becauseArgs)}, but it is missing {Formatter.Format(missing)}.");
        return Continue;
    }
 
    /// <summary>
    /// Asserts the collection contains <paramref name="expected"/> in that relative order. Other elements may
    /// appear in between (a subsequence match); use <see cref="ContainInConsecutiveOrder"/> to forbid gaps.
    /// </summary>
    public AndConstraint<CollectionAssertions<T>> ContainInOrder(params T[] expected)
        => ContainInOrder((IEnumerable<T>)expected, "");
 
    /// <summary>Asserts the collection contains <paramref name="expected"/> in that relative order (gaps allowed).</summary>
    public AndConstraint<CollectionAssertions<T>> ContainInOrder(IEnumerable<T> expected, string because = "", params object[] becauseArgs)
    {
        if (expected == null)
            throw new ArgumentNullException(nameof(expected));
 
        if (_items is null)
            throw Failure($"Expected collection to contain the expected items in order{Reason(because, becauseArgs)}, but it was <null>.");
 
        var wanted = expected.ToList();
        var matched = 0;
        if (_items is not null)
        {
            var comparer = EqualityComparer<T>.Default;
            foreach (var item in _items)
            {
                if (matched < wanted.Count && comparer.Equals(item, wanted[matched]))
                    matched++;
            }
        }
 
        Guard(_items is not null && matched == wanted.Count,
            $"Expected collection {Formatter.Format(_items)} to contain {Formatter.Format(wanted)} in order{Reason(because, becauseArgs)}, but {Formatter.Format(wanted.Skip(matched).FirstOrDefault())} was not found after the preceding items.");
        return Continue;
    }
 
    /// <summary>Asserts the collection contains <paramref name="expected"/> as one unbroken run, in that order.</summary>
    public AndConstraint<CollectionAssertions<T>> ContainInConsecutiveOrder(params T[] expected)
        => ContainInConsecutiveOrder((IEnumerable<T>)expected, "");
 
    /// <summary>Asserts the collection contains <paramref name="expected"/> as one unbroken run, in that order.</summary>
    public AndConstraint<CollectionAssertions<T>> ContainInConsecutiveOrder(IEnumerable<T> expected, string because = "", params object[] becauseArgs)
    {
        if (expected == null)
            throw new ArgumentNullException(nameof(expected));
 
        var wanted = expected.ToList();
        var comparer = EqualityComparer<T>.Default;
        var found = false;
        if (_items is not null)
        {
            for (var start = 0; start + wanted.Count <= _items.Count && !found; start++)
            {
                found = true;
                for (var i = 0; i < wanted.Count; i++)
                {
                    if (!comparer.Equals(_items[start + i], wanted[i]))
                    {
                        found = false;
                        break;
                    }
                }
            }
        }
 
        Guard(found,
            $"Expected collection {Formatter.Format(_items)} to contain {Formatter.Format(wanted)} consecutively and in order{Reason(because, becauseArgs)}, but it did not.");
        return Continue;
    }
 
    /// <summary>Asserts the collection satisfies <paramref name="predicate"/> as a whole (a null collection fails).</summary>
    public AndConstraint<CollectionAssertions<T>> Match(Func<IReadOnlyList<T>, bool> predicate, string because = "", params object[] becauseArgs)
    {
        if (predicate == null)
            throw new ArgumentNullException(nameof(predicate));
 
        Guard(_items is not null && predicate(_items),
            $"Expected collection {Formatter.Format(_items)} to match the predicate{Reason(because, becauseArgs)}, but it did not.");
        return Continue;
    }
 
    private AndConstraint<CollectionAssertions<T>> BeInOrder<TKey>(
        Func<T, TKey> keySelector, IComparer<T>? itemComparer, bool descending, string because, object[] becauseArgs)
    {
        var direction = descending ? "descending" : "ascending";
        int? offender = null;
        if (_items is not null)
        {
            // Strings are compared ordinally (like StringAssertions.Be) so the result never depends on the
            // machine's culture; pass StringComparer.CurrentCulture to opt back in.
            var keyComparer = typeof(TKey) == typeof(string)
                ? (IComparer<TKey>)(object)StringComparer.Ordinal
                : Comparer<TKey>.Default;
            for (var i = 1; i < _items.Count && offender is null; i++)
            {
                int order;
                if (itemComparer is not null)
                {
                    order = itemComparer.Compare(_items[i - 1], _items[i]);
                }
                else
                {
                    var left = keySelector(_items[i - 1]);
                    var right = keySelector(_items[i]);
                    // Fail with guidance, not the framework's localized "At least one object must implement IComparable".
                    if (left is not null && right is not null
                        && left is not IComparable && left is not IComparable<TKey>
                        && right is not IComparable && right is not IComparable<TKey>)
                    {
                        throw new InvalidOperationException(
                            $"Cannot check ordering: '{left.GetType()}' does not implement IComparable. " +
                            "Pass an IComparer<T>, or use the key-selector overload with a comparable key.");
                    }
 
                    order = keyComparer.Compare(left, right);
                }
                if (descending ? order < 0 : order > 0)
                    offender = i;
            }
        }
 
        if (_items is null)
            throw Failure($"Expected collection to be in {direction} order{Reason(because, becauseArgs)}, but it was <null>.");
 
        if (offender is { } index)
            throw Failure($"Expected collection {Formatter.Format(_items)} to be in {direction} order{Reason(because, becauseArgs)}, but item at index {index} ({Formatter.Format(_items[index])}) is out of order.");
 
        return Continue;
    }
 
    private static bool IsEquivalent(IReadOnlyList<T> actual, List<T> expected)
    {
        if (actual.Count != expected.Count)
            return false;
 
        var remaining = new List<T>(expected);
        var comparer = EqualityComparer<T>.Default;
 
        foreach (var item in actual)
        {
            var index = remaining.FindIndex(candidate => comparer.Equals(candidate, item));
            if (index < 0)
                return false;
 
            remaining.RemoveAt(index);
        }
 
        return remaining.Count == 0;
    }
 
    /// <summary>
    /// Asserts the collection is structurally equivalent to <paramref name="expected"/> (members compared
    /// recursively, order ignored unless <see cref="EquivalencyOptions.WithStrictOrdering"/>), unlike
    /// <see cref="BeEquivalentTo(IEnumerable{T}, string, object[])"/>, which uses the elements' own equality.
    /// Exclusion paths are relative to an element (<c>Excluding("Id")</c>).
    /// </summary>
    public AndConstraint<CollectionAssertions<T>> BeEquivalentTo<TExpected>(
        IEnumerable<TExpected> expected, Action<EquivalencyOptions> configure, string because = "", params object[] becauseArgs)
    {
        if (expected == null)
            throw new ArgumentNullException(nameof(expected));
        if (configure == null)
            throw new ArgumentNullException(nameof(configure));
 
        var expectedList = expected.ToList();
        if (_items is null)
            throw Failure($"Expected collection to be equivalent to {Formatter.Format(expectedList)}{Reason(because, becauseArgs)}, but found <null>.");
 
        var options = new EquivalencyOptions();
        configure(options);
        var differences = EquivalencyComparer.Compare(_items, expectedList, options, collectionOverload: true);
        if (differences.Count != 0)
            Guard(false, EquivalencyComparer.FailureMessage("collection", expectedList, differences, Reason(because, becauseArgs)));
        return Continue;
    }
}
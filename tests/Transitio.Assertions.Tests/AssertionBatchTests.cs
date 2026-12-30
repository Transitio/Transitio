using Transitio.Assertions;
 
namespace Transitio.Assertions.Tests;
 
public class OrderingAssertionTests
{
    [Fact]
    public void Ascending_accepts_sorted_ties_empty_and_single()
    {
        new[] { 1, 2, 2, 3 }.Should().BeInAscendingOrder();
        new int[0].Should().BeInAscendingOrder();
        new[] { 5 }.Should().BeInAscendingOrder();
    }
 
    [Fact]
    public void Ascending_rejects_unsorted_and_names_the_offender()
    {
        var ex = Assert.Throws<AssertionException>(() => new[] { 1, 3, 2 }.Should().BeInAscendingOrder("it was sorted"));
        Assert.Contains("index 2", ex.Message);
        Assert.Contains("because it was sorted", ex.Message);
        Assert.Throws<AssertionException>(() => ((IEnumerable<int>?)null).Should().BeInAscendingOrder());
    }
 
    [Fact]
    public void Descending_mirrors_ascending()
    {
        new[] { 3, 2, 2, 1 }.Should().BeInDescendingOrder();
        Assert.Throws<AssertionException>(() => new[] { 1, 2 }.Should().BeInDescendingOrder());
        Assert.Throws<AssertionException>(() => new[] { 3, 1, 2 }.Should().BeInDescendingOrder());
    }
 
    [Fact]
    public void Key_selector_and_comparer_overloads()
    {
        var people = new[] { ("Bo", 30), ("Al", 25) };
        people.Should().BeInDescendingOrder(p => p.Item2);
        Assert.Throws<AssertionException>(() => people.Should().BeInAscendingOrder(p => p.Item2));
 
        var reverse = Comparer<int>.Create((a, b) => b.CompareTo(a));
        new[] { 3, 2, 1 }.Should().BeInAscendingOrder(reverse);
        new[] { 1, 2, 3 }.Should().BeInDescendingOrder(reverse);
        Assert.Throws<ArgumentNullException>(() => new[] { 1 }.Should().BeInAscendingOrder((IComparer<int>)null!));
        Assert.Throws<ArgumentNullException>(() => new[] { 1 }.Should().BeInAscendingOrder((Func<int, int>)null!));
    }
}
 
public class SetAndSequenceAssertionTests
{
    [Fact]
    public void Subset()
    {
        new[] { 1, 1, 2 }.Should().BeSubsetOf(new[] { 1, 2, 3 });
        new int[0].Should().BeSubsetOf(new[] { 1 });
        var ex = Assert.Throws<AssertionException>(() => new[] { 1, 4 }.Should().BeSubsetOf(new[] { 1, 2 }));
        Assert.Contains("4", ex.Message);
        Assert.Throws<AssertionException>(() => ((IEnumerable<int>?)null).Should().BeSubsetOf(new[] { 1 }));
        Assert.Throws<ArgumentNullException>(() => new[] { 1 }.Should().BeSubsetOf(null!));
    }
 
    [Fact]
    public void Superset()
    {
        new[] { 1, 2, 3 }.Should().BeSupersetOf(new[] { 3, 1 });
        new[] { 1 }.Should().BeSupersetOf(new int[0]);
        var ex = Assert.Throws<AssertionException>(() => new[] { 1, 2 }.Should().BeSupersetOf(new[] { 2, 9 }));
        Assert.Contains("9", ex.Message);
        Assert.Throws<AssertionException>(() => ((IEnumerable<int>?)null).Should().BeSupersetOf(new int[0]));
        Assert.Throws<ArgumentNullException>(() => new[] { 1 }.Should().BeSupersetOf(null!));
    }
 
    [Fact]
    public void ContainInOrder_allows_gaps_but_not_reordering()
    {
        new[] { 1, 2, 3, 4 }.Should().ContainInOrder(1, 3, 4);
        new[] { 1, 2 }.Should().ContainInOrder();
        new[] { 1, 2, 1, 3 }.Should().ContainInOrder(1, 1, 3);
        Assert.Throws<AssertionException>(() => new[] { 1, 2, 3 }.Should().ContainInOrder(3, 1));
        Assert.Throws<AssertionException>(() => new[] { 1, 2, 3 }.Should().ContainInOrder(1, 2, 3, 4));
        Assert.Throws<AssertionException>(() => new[] { 1, 2 }.Should().ContainInOrder(1, 1));   // each match consumes an element
        Assert.Throws<AssertionException>(() => ((IEnumerable<int>?)null).Should().ContainInOrder());
        var ex = Assert.Throws<AssertionException>(() => new[] { 1, 2 }.Should().ContainInOrder(new[] { 2, 1 }, "order matters"));
        Assert.Contains("because order matters", ex.Message);
    }
 
    [Fact]
    public void ContainInConsecutiveOrder_requires_an_unbroken_run()
    {
        new[] { 1, 2, 3, 4 }.Should().ContainInConsecutiveOrder(2, 3);
        new[] { 1, 1, 2 }.Should().ContainInConsecutiveOrder(1, 2);   // a failed start must not hide a later one
        new[] { 1, 2 }.Should().ContainInConsecutiveOrder();
        Assert.Throws<AssertionException>(() => new[] { 1, 2, 3 }.Should().ContainInConsecutiveOrder(1, 3));
        Assert.Throws<AssertionException>(() => new[] { 1, 2 }.Should().ContainInConsecutiveOrder(2, 3));
        Assert.Throws<AssertionException>(() => ((IEnumerable<int>?)null).Should().ContainInConsecutiveOrder());
    }
 
    [Fact]
    public void Collection_Match()
    {
        new[] { 1, 2, 3 }.Should().Match(items => items.Sum() == 6);
        Assert.Throws<AssertionException>(() => new[] { 1 }.Should().Match(items => items.Count == 2));
        Assert.Throws<AssertionException>(() => ((IEnumerable<int>?)null).Should().Match(_ => true));
        Assert.Throws<ArgumentNullException>(() => new[] { 1 }.Should().Match(null!));
    }
}
 
public class PredicateMatchAssertionTests
{
    [Fact]
    public void Object_Match_checks_type_and_predicate()
    {
        object value = "hello";
        value.Should().Match<string>(s => s.Length == 5);
        Assert.Throws<AssertionException>(() => value.Should().Match<string>(s => s.Length == 4));
        Assert.Throws<AssertionException>(() => value.Should().Match<int>(_ => true));
        Assert.Throws<AssertionException>(() => ((object?)null).Should().Match<string>(_ => true));
        Assert.Throws<ArgumentNullException>(() => value.Should().Match<string>(null!));
    }
 
    [Fact]
    public void Comparable_and_numeric_Match()
    {
        5.Should().Match(n => n % 5 == 0).And.BeGreaterThan(1);
        new DateTime(2026, 1, 1).Should().Match(d => d.Year == 2026);
        Assert.Throws<AssertionException>(() => 5.Should().Match(n => n > 10));
        Assert.Throws<AssertionException>(() => ((int?)null).Should().Match(_ => true));
        Assert.Throws<ArgumentNullException>(() => 5.Should().Match(null!));
    }
}
 
public class BeCloseToTests
{
    private static readonly DateTime Noon = new(2026, 6, 1, 12, 0, 0, DateTimeKind.Utc);
 
    [Fact]
    public void DateTime_within_precision_both_directions_and_on_boundary()
    {
        Noon.AddMilliseconds(300).Should().BeCloseTo(Noon, TimeSpan.FromSeconds(1));
        Noon.AddMilliseconds(-300).Should().BeCloseTo(Noon, TimeSpan.FromSeconds(1));
        Noon.AddSeconds(1).Should().BeCloseTo(Noon, TimeSpan.FromSeconds(1));
        Noon.AddSeconds(-1).Should().BeCloseTo(Noon, TimeSpan.FromSeconds(1));
        Noon.Should().BeCloseTo(Noon, TimeSpan.Zero);
    }
 
    [Fact]
    public void DateTime_outside_precision_fails_with_useful_message()
    {
        var ex = Assert.Throws<AssertionException>(() => Noon.AddSeconds(2).Should().BeCloseTo(Noon, TimeSpan.FromSeconds(1), "clocks drift"));
        Assert.Contains("within", ex.Message);
        Assert.Contains("because clocks drift", ex.Message);
        Assert.Throws<AssertionException>(() => Noon.AddSeconds(-2).Should().BeCloseTo(Noon, TimeSpan.FromSeconds(1)));
        Assert.Throws<AssertionException>(() => ((DateTime?)null).Should().BeCloseTo(Noon, TimeSpan.FromDays(1)));
    }
 
    [Fact]
    public void Extremes_do_not_overflow()
    {
        Assert.Throws<AssertionException>(() => DateTime.MinValue.Should().BeCloseTo(DateTime.MaxValue, TimeSpan.FromDays(1)));
        Assert.Throws<AssertionException>(() => TimeSpan.MinValue.Should().BeCloseTo(TimeSpan.MaxValue, TimeSpan.FromDays(1)));
        DateTime.MaxValue.Should().BeCloseTo(DateTime.MaxValue, TimeSpan.Zero);
    }
 
    [Fact]
    public void Negative_precision_is_rejected()
        => Assert.Throws<ArgumentOutOfRangeException>(() => Noon.Should().BeCloseTo(Noon, TimeSpan.FromSeconds(-1)));
 
    [Fact]
    public void DateTimeOffset_compares_instants_across_offsets()
    {
        var a = new DateTimeOffset(2026, 6, 1, 12, 0, 0, TimeSpan.Zero);
        var sameInstantElsewhere = new DateTimeOffset(2026, 6, 1, 14, 0, 0, TimeSpan.FromHours(2));
        sameInstantElsewhere.Should().BeCloseTo(a, TimeSpan.Zero);
        a.AddMinutes(5).Should().BeCloseTo(a, TimeSpan.FromMinutes(5));
        Assert.Throws<AssertionException>(() => a.AddMinutes(6).Should().BeCloseTo(a, TimeSpan.FromMinutes(5)));
        Assert.Throws<AssertionException>(() => ((DateTimeOffset?)null).Should().BeCloseTo(a, TimeSpan.FromDays(1)));
    }
 
    [Fact]
    public void TimeSpan_closeness_and_chaining()
    {
        TimeSpan.FromSeconds(10.2).Should().BeCloseTo(TimeSpan.FromSeconds(10), TimeSpan.FromMilliseconds(250))
            .And.BeGreaterThan(TimeSpan.FromSeconds(10));
        Assert.Throws<AssertionException>(() => TimeSpan.FromSeconds(11).Should().BeCloseTo(TimeSpan.FromSeconds(10), TimeSpan.FromMilliseconds(250)));
    }
}
 
public class NullSubjectMessageTests
{
    private static IEnumerable<int>? Nothing => null;
 
    [Fact]
    public void Null_collection_is_reported_as_null_not_as_a_missing_element()
    {
        foreach (var act in new Action[]
        {
            () => Nothing.Should().BeSubsetOf(new[] { 1 }),
            () => Nothing.Should().BeSupersetOf(new[] { 1 }),
            () => Nothing.Should().ContainInOrder(1),
            () => Nothing.Should().ContainInOrder(new int[0]),
        })
        {
            var ex = Assert.Throws<AssertionException>(act);
            Assert.Contains("but it was <null>", ex.Message);
        }
    }
}
 
public class AssertionProbeTests
{
    [Fact]
    public void Ordering_with_null_elements_and_nullable_keys()
    {
        new string?[] { null, "a", "b" }.Should().BeInAscendingOrder();
        new string?[] { "b", "a", null }.Should().BeInDescendingOrder();
        new int?[] { null, 1, 2 }.Should().BeInAscendingOrder();
        Assert.Throws<AssertionException>(() => new string?[] { "a", null }.Should().BeInAscendingOrder());
    }
 
    [Fact]
    public void Ordering_of_NaN_is_consistent()
    {
        new[] { double.NaN, 1.0, 2.0 }.Should().BeInAscendingOrder();
    }
 
    [Fact]
    public void Chaining_across_new_and_old_assertions()
    {
        new[] { 1, 2, 3 }.Should().BeInAscendingOrder().And.HaveCount(3).And.BeSubsetOf(new[] { 1, 2, 3, 4 })
            .And.ContainInOrder(1, 3).And.ContainInConsecutiveOrder(2, 3).And.Match(l => l.Count == 3);
        new List<string> { "a", "b" }.Should().ContainInOrder("a", "b");
        new List<string> { "a", "b" }.Should().ContainInOrder(new[] { "a" }, "because");
    }
 
    [Fact]
    public void Value_equality_is_used_for_sets_of_records()
    {
        var a = new[] { (1, "x"), (2, "y") };
        a.Should().BeSubsetOf(new[] { (2, "y"), (1, "x"), (3, "z") });
    }
 
    [Fact]
    public void Match_on_each_numeric_type_and_nullable_subject()
    {
        5L.Should().Match(n => n == 5);
        2.5m.Should().Match(n => n > 2);
        ((double?)1.5).Should().Match(n => n > 1);
    }
 
    [Fact]
    public void Single_pass_iterators_are_asserted_once()
    {
        static IEnumerable<int> Gen() { yield return 1; yield return 2; }
        Gen().Should().BeInAscendingOrder().And.ContainInOrder(1, 2);
    }
}
 
public class OrderingStringAndComparabilityTests
{
    private sealed class Opaque { }
 
    private static void InCulture(string name, Action act)
    {
        var saved = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo(name);
            act();
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = saved;
        }
    }
 
    [Theory]
    [InlineData("en-US")]
    [InlineData("tr-TR")]
    [InlineData("sv-SE")]
    [InlineData("")]
    public void Strings_are_ordered_ordinally_whatever_the_current_culture(string culture)
    {
        InCulture(culture, () =>
        {
            new[] { "B", "a" }.Should().BeInAscendingOrder();           // ordinal: 'B' (66) < 'a' (97)
            new[] { "a", "B" }.Should().BeInDescendingOrder();
            Assert.Throws<AssertionException>(() => new[] { "a", "B" }.Should().BeInAscendingOrder());
            new[] { ("B", 1), ("a", 2) }.Should().BeInAscendingOrder(x => x.Item1);   // string key: same rule
        });
    }
 
    [Fact]
    public void Culture_aware_ordering_is_available_through_a_comparer()
    {
        InCulture("en-US", () =>
        {
            new[] { "a", "B" }.Should().BeInAscendingOrder(StringComparer.CurrentCulture);
            Assert.Throws<AssertionException>(() => new[] { "B", "a" }.Should().BeInAscendingOrder(StringComparer.CurrentCulture));
        });
    }
 
    [Fact]
    public void Non_comparable_elements_get_a_clear_usage_error()
    {
        var items = new[] { new Opaque(), new Opaque() };
        var ex = Assert.Throws<InvalidOperationException>(() => items.Should().BeInAscendingOrder());
        Assert.Contains("IComparer", ex.Message);
        Assert.Contains(nameof(Opaque), ex.Message);
        Assert.Throws<InvalidOperationException>(() => items.Should().BeInDescendingOrder(o => o));   // key selector returning the opaque type
 
        // The escape hatches work.
        items.Should().BeInAscendingOrder(Comparer<Opaque>.Create((_, _) => 0));
    }
 
    private readonly record struct Version(int N) : IComparable<Version>
    {
        public int CompareTo(Version other) => N.CompareTo(other.N);
    }
 
    private sealed class OnlyGenericComparable : IComparable<OnlyGenericComparable>
    {
        public int N { get; init; }
        public int CompareTo(OnlyGenericComparable? other) => N.CompareTo(other!.N);
    }
 
    [Fact]
    public void Types_implementing_only_the_generic_IComparable_are_accepted()
    {
        new[] { new OnlyGenericComparable { N = 1 }, new OnlyGenericComparable { N = 2 } }.Should().BeInAscendingOrder();
        new[] { new Version(1), new Version(2) }.Should().BeInAscendingOrder();
        Assert.Throws<AssertionException>(() => new[] { new Version(2), new Version(1) }.Should().BeInAscendingOrder());
    }
 
    [Fact]
    public void Exceptions_from_a_custom_comparer_are_not_rewrapped()
    {
        var boom = Comparer<int>.Create((_, _) => throw new ArgumentException("custom"));
        var ex = Assert.Throws<ArgumentException>(() => new[] { 1, 2 }.Should().BeInAscendingOrder(boom));
        Assert.Equal("custom", ex.Message);
    }
}
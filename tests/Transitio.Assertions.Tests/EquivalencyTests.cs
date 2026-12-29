using Transitio.Assertions;
 
namespace Transitio.Assertions.Tests;
 
public class EquivalencyTests
{
    public class Address { public string? City { get; set; } public string? Zip { get; set; } }
    public class Line { public int Id { get; set; } public string? Sku { get; set; } public decimal Price { get; set; } }
    public class Order
    {
        public int Id { get; set; }
        public string? Customer { get; set; }
        public Address? Address { get; set; }
        public List<Line> Lines { get; set; } = new();
        public Dictionary<string, int> Quantities { get; set; } = new();
        public string Internal = "field";
    }
    public class OrderDto { public int Id { get; set; } public string? Customer { get; set; } public string? Extra { get; set; } }
    public record Point(int X, int Y);
    public enum Color { Red, Green }
 
    private static Order SampleOrder() => new()
    {
        Id = 1, Customer = "Ada", Address = new Address { City = "Oslo", Zip = "0150" },
        Lines = { new Line { Id = 10, Sku = "A", Price = 1.5m }, new Line { Id = 11, Sku = "B", Price = 2m } },
        Quantities = { ["A"] = 1, ["B"] = 2 },
    };
 
    private static string Fail(Action act)
    {
        var ex = Assert.Throws<AssertionException>(act);
        return ex.Message;
    }
 
    // ---- basics
 
    [Fact]
    public void EqualGraphs_Pass()
        => SampleOrder().Should().BeEquivalentTo(SampleOrder());
 
    [Fact]
    public void LeafTypes_UseEquals()
    {
        ((object)5).Should().BeEquivalentTo(5);
        ((object)"a").Should().BeEquivalentTo("a");
        ((object)Color.Red).Should().BeEquivalentTo(Color.Red);
        ((object)new DateTime(2026, 1, 1)).Should().BeEquivalentTo(new DateTime(2026, 1, 1));
        ((object)Guid.Empty).Should().BeEquivalentTo(Guid.Empty);
        Assert.Contains("expected 6, found 5", Fail(() => ((object)5).Should().BeEquivalentTo(6)));
    }
 
    [Fact]
    public void NumericTypesAreNotSilentlyConverted()
    {
        var message = Fail(() => ((object)1).Should().BeEquivalentTo(1L));
        Assert.Contains("expected 1 (Int64), found 1 (Int32)", message);
    }
 
    [Fact]
    public void NullHandling()
    {
        ((object?)null).Should().BeEquivalentTo(null);
        Assert.Contains("expected <null>, found", Fail(() => new Order().Should().BeEquivalentTo(null)));
        Assert.Contains("found <null>", Fail(() => ((object?)null).Should().BeEquivalentTo(new Order())));
    }
 
    [Fact]
    public void MemberDifferences_AreReportedWithPaths_AllAtOnce()
    {
        var actual = SampleOrder();
        actual.Address!.City = "Bergen";
        actual.Customer = "Bob";
 
        var message = Fail(() => actual.Should().BeEquivalentTo(SampleOrder()));
 
        Assert.Contains("found 2 differences", message);
        Assert.Contains("- Customer: expected \"Ada\", found \"Bob\"", message);
        Assert.Contains("- Address.City: expected \"Oslo\", found \"Bergen\"", message);
    }
 
    [Fact]
    public void SingleDifference_UsesSingularWording_AndBecause()
    {
        var actual = SampleOrder();
        actual.Id = 2;
 
        var message = Fail(() => actual.Should().BeEquivalentTo(SampleOrder(), "ids matter"));
 
        Assert.Contains("found 1 difference:", message);
        Assert.Contains("because ids matter", message);
    }
 
    // ---- expectation-driven
 
    [Fact]
    public void AnonymousExpectation_ComparesOnlyItsMembers()
    {
        SampleOrder().Should().BeEquivalentTo(new { Id = 1, Address = new { City = "Oslo" } });
        Assert.Contains("Address.City", Fail(() => SampleOrder().Should().BeEquivalentTo(new { Address = new { City = "Rome" } })));
    }
 
    [Fact]
    public void SubjectMayBeADifferentType_WithExtraMembers()
    {
        var dto = new OrderDto { Id = 1, Customer = "Ada", Extra = "ignored" };
        dto.Should().BeEquivalentTo(new { Id = 1, Customer = "Ada" });
        new Order { Id = 1, Customer = "Ada" }.Should().BeEquivalentTo(new OrderDto { Id = 1, Customer = "Ada", Extra = null }, o => o.Excluding("Extra"));
    }
 
    [Fact]
    public void MemberMissingOnTheSubject_IsADifference()
    {
        var message = Fail(() => new { Id = 1 }.Should().BeEquivalentTo(new { Id = 1, Name = "x" }));
        Assert.Contains("Name: the member does not exist", message);
    }
 
    [Fact]
    public void PublicFieldsAreCompared_PrivateOnesAndIndexersAreNot()
    {
        var actual = SampleOrder();
        actual.Internal = "changed";
        Assert.Contains("Internal", Fail(() => actual.Should().BeEquivalentTo(SampleOrder())));
 
        new WithHidden("a", 1).Should().BeEquivalentTo(new WithHidden("a", 2));   // the private member differs, so it is ignored
        new WithIndexer().Should().BeEquivalentTo(new WithIndexer());
    }
 
    private class WithHidden { private readonly int _secret; public WithHidden(string name, int secret) { Name = name; _secret = secret; } public string Name { get; } public int Peek => 0 * _secret; }
    private class WithIndexer { public int this[int i] => i; public string Name => "n"; }
 
    [Fact]
    public void RecordsAreComparedByMembers()
    {
        new Point(1, 2).Should().BeEquivalentTo(new Point(1, 2));
        Assert.Contains("Y: expected 3, found 2", Fail(() => new Point(1, 2).Should().BeEquivalentTo(new Point(1, 3))));
    }
 
    [Fact]
    public void TypeWithoutPublicMembers_FallsBackToEquals()
    {
        var shared = new object();
        shared.Should().BeEquivalentTo(shared);
        Fail(() => new object().Should().BeEquivalentTo(new object()));
    }
 
    [Fact]
    public void ThrowingGetter_IsADifference_NotAnException()
    {
        var message = Fail(() => new Throwing().Should().BeEquivalentTo(new { Boom = 1 }));
        Assert.Contains("Boom: reading the actual value threw InvalidOperationException: nope", message);
    }
 
    private class Throwing { public int Boom => throw new InvalidOperationException("nope"); }
 
    // ---- collections
 
    [Fact]
    public void Collections_IgnoreOrderByDefault()
    {
        var actual = SampleOrder();
        actual.Lines.Reverse();
        actual.Should().BeEquivalentTo(SampleOrder());
    }
 
    [Fact]
    public void WithStrictOrdering_ChecksPositions()
    {
        var actual = SampleOrder();
        actual.Lines.Reverse();
 
        var message = Fail(() => actual.Should().BeEquivalentTo(SampleOrder(), o => o.WithStrictOrdering()));
 
        Assert.Contains("Lines[0].Id: expected 10, found 11", message);
    }
 
    [Fact]
    public void CountMismatch_IsReported()
    {
        var actual = SampleOrder();
        actual.Lines.RemoveAt(1);
        var message = Fail(() => actual.Should().BeEquivalentTo(SampleOrder()));
        Assert.Contains("Lines: expected 2 item(s)", message);
        Assert.Contains("found 1", message);
    }
 
    [Fact]
    public void UnmatchedItem_IsReported_ByExpectedIndex()
    {
        var actual = SampleOrder();
        actual.Lines[1].Sku = "Z";
        var message = Fail(() => actual.Should().BeEquivalentTo(SampleOrder()));
        Assert.Contains("Lines[1].Sku: expected \"B\", found \"Z\"", message);
        Assert.DoesNotContain("Lines[0]", message);
    }
 
    [Fact]
    public void SeveralUnmatchedItems_AreEachDiffedAgainstALeftover()
    {
        var actual = new List<Point> { new(1, 1), new(2, 2), new(3, 3) };
        var expected = new List<Point> { new(1, 1), new(2, 9), new(3, 8) };
 
        var message = Fail(() => ((object)actual).Should().BeEquivalentTo(expected));
 
        Assert.Contains("found 2 differences", message);
        Assert.Contains("[1].Y: expected 9, found 2", message);
        Assert.Contains("[2].Y: expected 8, found 3", message);
    }
 
    [Fact]
    public void Duplicates_AreMatchedOneToOne()
    {
        new[] { 1, 2, 1 }.Select(i => new Point(i, 0)).ToList().Should()
            .BeEquivalentTo(new[] { 1, 1, 2 }.Select(i => new Point(i, 0)).ToList(), _ => { }, "dups");
        Fail(() => new[] { 1, 1, 2 }.Select(i => new Point(i, 0)).ToList().Should()
            .BeEquivalentTo(new[] { 1, 2, 2 }.Select(i => new Point(i, 0)).ToList(), _ => { }));
    }
 
    [Fact]
    public void PartialExpectations_CanNeedBacktrackingToMatch()
    {
        // The first expected item {Id=1} also matches the first actual item, which the second expectation
        // {Id=1,Sku="A"} needs: a greedy pick would fail here, a real matching succeeds.
        var actual = new[] { new Line { Id = 1, Sku = "A" }, new Line { Id = 1, Sku = "B" } };
        var expected = new object[] { new { Id = 1 }, new { Id = 1, Sku = "B" } };
        ((object)actual).Should().BeEquivalentTo(expected);
        ((object)actual).Should().BeEquivalentTo(expected.Reverse().ToArray());
    }
 
    [Fact]
    public void ArraysAndOtherEnumerables_Work()
    {
        ((object)new[] { 3, 1, 2 }).Should().BeEquivalentTo(new List<int> { 1, 2, 3 });
        Fail(() => ((object)new[] { 1, 2 }).Should().BeEquivalentTo(new[] { 1, 3 }));
    }
 
    [Fact]
    public void ACollectionExpectedButANonCollectionFound_IsADifference()
        => Assert.Contains("expected a collection", Fail(() => ((object)new Point(1, 1)).Should().BeEquivalentTo(new[] { 1 })));
 
    [Fact]
    public void StringIsNeverTreatedAsACollection()
        => Assert.Contains("expected \"abc\", found \"abd\"", Fail(() => ((object)"abd").Should().BeEquivalentTo("abc")));
 
    // ---- dictionaries
 
    [Fact]
    public void Dictionaries_MatchByKey_AndCompareValues()
    {
        var actual = SampleOrder();
        actual.Quantities["B"] = 5;
        actual.Quantities.Remove("A");
        actual.Quantities["C"] = 1;
 
        var message = Fail(() => actual.Should().BeEquivalentTo(SampleOrder()));
 
        Assert.Contains("Quantities[A]: the key \"A\" is missing", message);
        Assert.Contains("Quantities[B]: expected 2, found 5", message);
        Assert.Contains("Quantities: found the unexpected key \"C\"", message);
    }
 
    [Fact]
    public void ReadOnlyDictionaries_AreRecognised()
    {
        IReadOnlyDictionary<string, int> a = new Dictionary<string, int> { ["x"] = 1 };
        IReadOnlyDictionary<string, int> b = new Dictionary<string, int> { ["x"] = 2 };
        ((object)a).Should().BeEquivalentTo(a);
        Assert.Contains("[x]: expected 2, found 1", Fail(() => ((object)a).Should().BeEquivalentTo(b)));
    }
 
    [Fact]
    public void DictionaryExpectedButSomethingElseFound()
        => Assert.Contains("expected a dictionary", Fail(() => ((object)new[] { 1 }).Should().BeEquivalentTo(new Dictionary<string, int>())));
 
    // ---- options
 
    [Fact]
    public void Excluding_ByString_SkipsMembers_AtAnyDepth()
    {
        var actual = SampleOrder();
        actual.Id = 99;
        actual.Address!.Zip = "9999";
        actual.Lines[0].Id = 77;
        actual.Lines[1].Id = 78;
 
        actual.Should().BeEquivalentTo(SampleOrder(), o => o.Excluding("Id").Excluding("Address.Zip").Excluding("Lines[].Id"));
        Fail(() => actual.Should().BeEquivalentTo(SampleOrder(), o => o.Excluding("Id").Excluding("Address.Zip")));
    }
 
    [Fact]
    public void Excluding_ByExpression_SkipsMembers()
    {
        var actual = SampleOrder();
        actual.Id = 99;
        actual.Address!.City = "X";
 
        actual.Should().BeEquivalentTo(SampleOrder(), o => o.Excluding<Order>(x => x.Id).Excluding<Order>(x => x.Address!.City));
    }
 
    [Fact]
    public void Excluding_Validates()
    {
        Assert.Throws<ArgumentException>(() => new EquivalencyOptions().Excluding(" "));
        Assert.Throws<ArgumentNullException>(() => new EquivalencyOptions().Excluding<Order>(null!));
        Assert.Throws<ArgumentException>(() => new EquivalencyOptions().Excluding<Order>(x => x.Lines.Count + 1));
    }
 
    [Fact]
    public void Excluding_AMissingDictionaryKey_IsHonoured()
    {
        var actual = SampleOrder();
        actual.Quantities.Remove("A");
        actual.Should().BeEquivalentTo(SampleOrder(), o => o.Excluding("Quantities[]"));
    }
 
    [Fact]
    public void UsingStringComparison_ChangesStringEquality()
    {
        var actual = new { Name = "ADA" };
        Fail(() => actual.Should().BeEquivalentTo(new { Name = "ada" }));
        actual.Should().BeEquivalentTo(new { Name = "ada" }, o => o.UsingStringComparison(StringComparison.OrdinalIgnoreCase));
    }
 
    [Fact]
    public void WithMaxDepth_LimitsNesting()
    {
        var actual = new { A = new { B = new { C = 1 } } };
        var expected = new { A = new { B = new { C = 2 } } };
 
        Assert.Contains("maximum comparison depth of 2", Fail(() => actual.Should().BeEquivalentTo(expected, o => o.WithMaxDepth(2))));
        Assert.Contains("A.B.C: expected 2, found 1", Fail(() => actual.Should().BeEquivalentTo(expected)));
        Assert.Throws<ArgumentOutOfRangeException>(() => new EquivalencyOptions().WithMaxDepth(0));
    }
 
    [Fact]
    public void NullConfigureAction_Throws()
        => Assert.Throws<ArgumentNullException>(() => SampleOrder().Should().BeEquivalentTo(SampleOrder(), (Action<EquivalencyOptions>)null!));
 
    // ---- cycles
 
    public class Node { public string? Name { get; set; } public Node? Next { get; set; } }
 
    [Fact]
    public void CyclicGraphs_Terminate_AndStillReportRealDifferences()
    {
        Node Ring(string second) { var a = new Node { Name = "a" }; var b = new Node { Name = second, Next = a }; a.Next = b; return a; }
 
        Ring("b").Should().BeEquivalentTo(Ring("b"));
        Assert.Contains("Next.Name: expected \"c\", found \"b\"", Fail(() => Ring("b").Should().BeEquivalentTo(Ring("c"))));
    }
 
    // ---- NotBeEquivalentTo
 
    [Fact]
    public void NotBeEquivalentTo_PassesWhenDifferent_FailsWhenEquivalent()
    {
        SampleOrder().Should().NotBeEquivalentTo(new { Id = 2 });
        Assert.Contains("not to be equivalent", Fail(() => SampleOrder().Should().NotBeEquivalentTo(new { Id = 1 }, "same id")));
        SampleOrder().Should().NotBeEquivalentTo(new { Id = 2 }, o => o.Excluding("Customer"));
    }
 
    // ---- message cap
 
    [Fact]
    public void ManyDifferences_AreCappedAtTwenty()
    {
        var actual = Enumerable.Range(0, 30).Select(i => new Point(i, i)).ToList();
        var expected = Enumerable.Range(0, 30).Select(i => new Point(i + 100, i)).ToList();
 
        var message = Fail(() => ((object)actual).Should().BeEquivalentTo(expected, o => o.WithStrictOrdering()));
 
        Assert.Contains("found 30 differences", message);
        Assert.Contains("... and 10 more", message);
        Assert.Equal(20, message.Split('\n').Count(l => l.StartsWith("- [")));
    }
 
    // ---- collection overload
 
    [Fact]
    public void CollectionOverload_ComparesElementsStructurally_WithElementRelativeExclusions()
    {
        var actual = new List<OrderDto> { new() { Id = 2, Customer = "B" }, new() { Id = 1, Customer = "A" } };
        var expected = new[] { new { Id = 1, Customer = "A" }, new { Id = 2, Customer = "B" } };
 
        actual.Should().BeEquivalentTo(expected, _ => { });
        Assert.Contains("[0].Customer: expected \"A\", found \"B\"", Fail(() => actual.Should().BeEquivalentTo(expected, o => o.WithStrictOrdering())));
 
        var withIds = new List<OrderDto> { new() { Id = 7, Customer = "A" } };
        withIds.Should().BeEquivalentTo(new[] { new OrderDto { Id = 1, Customer = "A" } }, o => o.Excluding("Id"));
    }
 
    [Fact]
    public void CollectionOverload_NullSubject_ArgumentChecks()
    {
        IEnumerable<OrderDto>? none = null;
        Assert.Contains("found <null>", Fail(() => none.Should().BeEquivalentTo(new[] { new OrderDto() }, _ => { })));
        Assert.Throws<ArgumentNullException>(() => new List<int>().Should().BeEquivalentTo<int>(null!, _ => { }));
        Assert.Throws<ArgumentNullException>(() => new List<int>().Should().BeEquivalentTo(new[] { 1 }, (Action<EquivalencyOptions>)null!));
    }
 
    [Fact]
    public void ExistingCollectionBeEquivalentTo_KeepsUsingElementEquality()
    {
        new[] { 1, 2 }.Should().BeEquivalentTo(new[] { 2, 1 });
        var a = new List<OrderDto> { new() { Id = 1 } };
        Fail(() => a.Should().BeEquivalentTo(new List<OrderDto> { new() { Id = 1 } }));   // distinct instances, no Equals
    }
 
    // ---- gaps found by mutation checks
 
    [Fact]
    public void Excluding_ACollectionElementOrDictionaryValue_SkipsThem()
    {
        var actual = SampleOrder();
        actual.Quantities["B"] = 99;
        actual.Lines[0].Sku = "changed";
        actual.Lines[1].Price = 100m;
 
        actual.Should().BeEquivalentTo(SampleOrder(), o => o.Excluding("Quantities[]").Excluding("Lines[]").WithStrictOrdering());
        Fail(() => actual.Should().BeEquivalentTo(SampleOrder(), o => o.Excluding("Quantities[]")));
    }
 
    public class Twin { public Address? First { get; set; } public Address? Second { get; set; } }
 
    [Fact]
    public void ASharedObject_IsComparedAtEveryPlaceItIsReferenced()
    {
        var shared = new Address { City = "Oslo" };
        var expectedShared = new Address { City = "Rome" };
        var actual = new Twin { First = shared, Second = shared };
        var expected = new Twin { First = expectedShared, Second = expectedShared };
 
        // First.City is excluded, so only the second visit of the same (actual, expected) pair can fail.
        var message = Fail(() => actual.Should().BeEquivalentTo(expected, o => o.Excluding("First.City")));
        Assert.Contains("Second.City: expected \"Rome\", found \"Oslo\"", message);
    }
 
    [Fact]
    public void CollectionOverload_NestedCollections_UseTheNormalIndexPattern()
    {
        var actual = new List<Order> { SampleOrder() };
        actual[0].Lines[0].Id = 5;
        var expected = new List<Order> { SampleOrder() };
 
        actual.Should().BeEquivalentTo(expected, o => o.Excluding("Lines[].Id"));
        Fail(() => actual.Should().BeEquivalentTo(expected, o => o.Excluding("Lines.Id")));
        Fail(() => actual.Should().BeEquivalentTo(expected, o => o.Excluding("[].Lines[].Id")));
    }
}
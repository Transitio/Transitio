using System.Collections.Immutable;
using System.Diagnostics;
using System.Text.Json;
using Transitio.Assertions;
 
namespace Transitio.Assertions.Tests;
 
// Second review round for BeEquivalentTo.
public class EquivalencyReview2Tests
{
    private static string Fail(Action act) => Assert.Throws<AssertionException>(act).Message;
 
    public class Throwing
    {
        private readonly int _id;
        public Throwing(int id) => _id = id;
        public int Id => _id;
        public int Boom => throw new InvalidOperationException("boom");
    }
 
    [Fact]
    public void NotBeEquivalentTo_OnReorderedItemsWithUnreadableMembers_IsInconclusive_NotPassing()
    {
        var actual = new[] { new Throwing(1), new Throwing(2) };
        var other = new[] { new Throwing(2), new Throwing(1) };
 
        var message = Fail(() => ((object)actual).Should().NotBeEquivalentTo(other));
 
        Assert.Contains("decide", message);
    }
 
    [Fact]
    public void AlternatingValuesAgainstAllOnes_FailsQuickly()
    {
        var actual = Enumerable.Range(0, 1000).Select(i => i % 2).ToList();
        var expected = Enumerable.Repeat(1, 1000).ToList();
 
        var timer = Stopwatch.StartNew();
        Fail(() => actual.Should().BeEquivalentTo(expected, _ => { }));
        timer.Stop();
 
        Assert.True(timer.ElapsedMilliseconds < 20000, $"took {timer.ElapsedMilliseconds} ms");
    }
 
    [Fact]
    public void AlternatingValuesAgainstTheSortedValues_PassQuickly()
    {
        var actual = Enumerable.Range(0, 1000).Select(i => i % 2).ToList();
        var expected = actual.OrderBy(x => x).ToList();
 
        var timer = Stopwatch.StartNew();
        actual.Should().BeEquivalentTo(expected, _ => { });
        timer.Stop();
 
        Assert.True(timer.ElapsedMilliseconds < 2000, $"took {timer.ElapsedMilliseconds} ms");
    }
 
    public class Holder<T> { public T? A { get; set; } }
 
    [Fact]
    public void DefaultImmutableArray_OnBothSides_IsEquivalent()
        => new Holder<ImmutableArray<int>> { A = default }.Should().BeEquivalentTo(new Holder<ImmutableArray<int>> { A = default });
 
    [Fact]
    public void DefaultArraySegment_OnBothSides_IsEquivalent()
        => new Holder<ArraySegment<int>> { A = default }.Should().BeEquivalentTo(new Holder<ArraySegment<int>> { A = default });
 
    [Fact]
    public void DefaultJsonElement_OnBothSides_IsEquivalent()
        => new Holder<JsonElement> { A = default }.Should().BeEquivalentTo(new Holder<JsonElement> { A = default });
 
    public class SpanHolder { public int Id { get; set; } public ReadOnlySpan<int> Span => new[] { 1, 2 }; }
 
    [Fact]
    public void ARefStructProperty_IsSkipped_NotThrown()
        => new SpanHolder { Id = 1 }.Should().BeEquivalentTo(new SpanHolder { Id = 1 });
 
    [Fact]
    public void DateTimesDifferingByAMillisecond_AreShownDifferently()
    {
        var a = new DateTime(2026, 1, 1, 10, 0, 0, 0);
        var message = Fail(() => ((object)a).Should().BeEquivalentTo(a.AddMilliseconds(1)));
 
        var parts = message.Split(new[] { "expected ", ", found " }, StringSplitOptions.None);
        Assert.NotEqual(parts[1], parts[2].Split('\n')[0]);
    }
 
    [Fact]
    public void IntVersusLong_MessageNamesTheTypes()
    {
        var message = Fail(() => ((object)1).Should().BeEquivalentTo(1L));
 
        Assert.Contains("Int64", message);
        Assert.Contains("Int32", message);
    }
 
    public class WithNullable { public int Id { get; set; } public DateTime? D { get; set; } }
 
    [Fact]
    public void ExcludingTheValueOfANullable_ExcludesTheMember()
        => new WithNullable { Id = 1, D = DateTime.Today }.Should()
            .BeEquivalentTo(new WithNullable { Id = 1, D = null }, o => o.Excluding<WithNullable>(x => x.D!.Value));
 
    public class Node { public int V { get; set; } public List<Node> Kids { get; set; } = new(); }
 
    private static Node Chain(int levels, int leaf)
    {
        var node = new Node { V = leaf };
        for (var i = 0; i < levels; i++)
            node = new Node { V = i, Kids = { node } };
        return node;
    }
 
    [Fact]
    public void DeepNestedCollections_DifferingAtTheLeaf_FailInReasonableTime()
    {
        var timer = Stopwatch.StartNew();
        Fail(() => Chain(16, 1).Should().BeEquivalentTo(Chain(16, 2), o => o.WithMaxDepth(200)));
        timer.Stop();
 
        Assert.True(timer.ElapsedMilliseconds < 3000, $"took {timer.ElapsedMilliseconds} ms");
    }
 
    public readonly struct Tags : IEquatable<Tags>
    {
        public Tags(List<string> values) => Values = values;
        public List<string> Values { get; }
        public bool Equals(Tags other) => Values.SequenceEqual(other.Values);
        public override bool Equals(object? obj) => obj is Tags t && Equals(t);
        public override int GetHashCode() => 0;
    }
 
    [Fact]
    public void AStructWhoseEqualsAssumesContent_IsComparedByMembers_NotCrashed()
        => ((object)new Tags(new List<string> { "a" })).Should().BeEquivalentTo(new Tags(new List<string> { "a" }));
 
    public readonly struct KeyOnly : IEquatable<KeyOnly>
    {
        public KeyOnly(int id, string note) { Id = id; Note = note; }
        public int Id { get; }
        public string Note { get; }
        public bool Equals(KeyOnly other) => Id == other.Id;
        public override bool Equals(object? obj) => obj is KeyOnly k && Equals(k);
        public override int GetHashCode() => Id;
    }
 
    [Fact]
    public void AStructWithAKeyOnlyEquals_StillDiffersOnItsOtherMembers()
        => Fail(() => ((object)new KeyOnly(0, "a")).Should().BeEquivalentTo(new KeyOnly(0, "b")));
 
    public class Bad { public string Boom => throw new InvalidOperationException("x"); public int Id { get; set; } }
 
    [Fact]
    public void ADefiniteDifference_IsNotHiddenBy_AnEarlierInconclusiveOne_InsideACollection()
        => ((object)new[] { new Bad { Id = 1 } }).Should().NotBeEquivalentTo(new[] { new Bad { Id = 2 } });
 
    [Fact]
    public void ADefaultImmutableArrayAgainstAPopulatedOne_IsADefiniteDifference()
    {
        new Holder<ImmutableArray<int>> { A = default }.Should().NotBeEquivalentTo(new Holder<ImmutableArray<int>> { A = ImmutableArray.Create(1) });
        Fail(() => new Holder<ImmutableArray<int>> { A = default }.Should().BeEquivalentTo(new Holder<ImmutableArray<int>> { A = ImmutableArray.Create(1) }));
        new Holder<ArraySegment<int>> { A = default }.Should().NotBeEquivalentTo(new Holder<ArraySegment<int>> { A = new ArraySegment<int>(new[] { 1 }) });
    }
}
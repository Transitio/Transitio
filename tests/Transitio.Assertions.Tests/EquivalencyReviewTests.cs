using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Transitio.Assertions;
 
namespace Transitio.Assertions.Tests;
 
// Regression tests for defects found while reviewing BeEquivalentTo.
public class EquivalencyReviewTests
{
    private static string Fail(Action act) => Assert.Throws<AssertionException>(act).Message;
    private static KeyValuePair<string, int> K(string k, int v) => new(k, v);
    private static void Eq(object? actual, object? expected, Action<EquivalencyOptions>? o = null)
        => actual.Should().BeEquivalentTo(expected, o ?? (_ => { }));
 
    // ---- a sequence of key/value pairs is a sequence, not a dictionary
 
    [Fact]
    public void ListOfKeyValuePairs_DuplicateCountMatters()
        => Fail(() => Eq(new[] { K("a", 1), K("a", 1), K("a", 1) }, new[] { K("a", 1) }));
 
    [Fact]
    public void ListOfKeyValuePairs_IdenticalListsWithDuplicateKeys_Pass()
        => Eq(new List<KeyValuePair<string, int>> { K("a", 1), K("a", 2) }, new List<KeyValuePair<string, int>> { K("a", 2), K("a", 1) });
 
    [Fact]
    public void ListOfKeyValuePairs_DifferentDuplicates_Fail()
        => Fail(() => Eq(new[] { K("a", 1), K("a", 2) }, new[] { K("a", 2), K("a", 2) }));
 
    [Fact]
    public void ListOfKeyValuePairs_HonoursStrictOrdering()
        => Fail(() => Eq(new[] { K("a", 1), K("b", 2) }, new[] { K("b", 2), K("a", 1) }, o => o.WithStrictOrdering()));
 
    [Fact]
    public void RealDictionaries_StillMatchByKey()
    {
        Eq(new Dictionary<string, int> { ["a"] = 1, ["b"] = 2 }, new Dictionary<string, int> { ["b"] = 2, ["a"] = 1 });
        Eq(new SortedDictionary<string, int> { ["a"] = 1 }, new Dictionary<string, int> { ["a"] = 1 });
        Eq(new Dictionary<string, int> { ["a"] = 1 } as IReadOnlyDictionary<string, int>, new Dictionary<string, int> { ["a"] = 1 });
    }
 
    // ---- types whose content is not in public properties
 
    [Fact]
    public void JsonElements_CompareByContent()
    {
        Eq(JsonDocument.Parse("{\"a\":1}").RootElement, JsonDocument.Parse("{\"a\": 1}").RootElement);
        Fail(() => Eq(JsonDocument.Parse("{\"a\":1}").RootElement, JsonDocument.Parse("{\"a\":2}").RootElement));
    }
 
    [Fact]
    public void JsonElementMember_ComparesByContent()
    {
        var a = new { Doc = JsonDocument.Parse("{\"a\":1}").RootElement };
        var b = new { Doc = JsonDocument.Parse("{\"a\":2}").RootElement };
 
        Fail(() => Eq(a, b));
    }
 
    [Fact]
    public void JsonNodes_CompareByContent()
    {
        Eq(JsonNode.Parse("{\"a\":1}"), JsonNode.Parse("{\"a\":1}"));
        Fail(() => Eq(JsonNode.Parse("{\"a\":1}"), JsonNode.Parse("{\"a\":2}")));
    }
 
    [Fact]
    public void StringBuilders_CompareByText()
    {
        Eq(new StringBuilder("abc"), new StringBuilder("abc"));
        Fail(() => Eq(new StringBuilder("abc"), new StringBuilder("xyz")));
    }
 
    [Fact]
    public void Regexes_CompareByPatternAndOptions()
    {
        Eq(new Regex("a"), new Regex("a"));
        Fail(() => Eq(new Regex("a"), new Regex("b")));
        Fail(() => Eq(new Regex("a"), new Regex("a", RegexOptions.IgnoreCase)));
    }
 
    [Fact]
    public void IPAddresses_AreLeaves()
    {
        Eq(IPAddress.Parse("10.0.0.1"), IPAddress.Parse("10.0.0.1"));
        Fail(() => Eq(IPAddress.Parse("10.0.0.1"), IPAddress.Parse("10.0.0.2")));
    }
 
    [Fact]
    public void Memory_ComparesByContent()
    {
        Eq(new { D = new ReadOnlyMemory<byte>(new byte[] { 1, 2 }) }, new { D = new ReadOnlyMemory<byte>(new byte[] { 1, 2 }) });
        Fail(() => Eq(new { D = new ReadOnlyMemory<byte>(new byte[] { 1, 2 }) }, new { D = new ReadOnlyMemory<byte>(new byte[] { 1, 3 }) }));
        Eq(new { D = new Memory<int>(new[] { 1 }) }, new { D = new Memory<int>(new[] { 1 }) });
        Fail(() => Eq(new { D = new Memory<int>(new[] { 1 }) }, new { D = new Memory<int>(new[] { 2 }) }));
    }
 
    // ---- NotBeEquivalentTo must not pass when the comparison could not be completed
 
    public class Node { public int V { get; set; } public Node? Next { get; set; } }
 
    private static Node Chain(int length)
    {
        var head = new Node { V = 0 };
        var current = head;
        for (var i = 1; i < length; i++)
            current = current.Next = new Node { V = i };
        return head;
    }
 
    [Fact]
    public void NotBeEquivalentTo_DeepIdenticalGraph_Fails_RatherThanPassingOnTheDepthLimit()
    {
        var chain = Chain(12);
 
        var message = Fail(() => chain.Should().NotBeEquivalentTo(chain));
 
        Assert.Contains("depth", message);
    }
 
    [Fact]
    public void NotBeEquivalentTo_DeepGraphsThatReallyDiffer_StillPass()
    {
        var a = Chain(12);
        var b = Chain(12);
        b.V = 99;
 
        a.Should().NotBeEquivalentTo(b);
    }
 
    [Fact]
    public void NotBeEquivalentTo_WithRaisedDepth_StillPassesForEquivalentFailsCorrectly()
    {
        var chain = Chain(12);
 
        Fail(() => chain.Should().NotBeEquivalentTo(chain, o => o.WithMaxDepth(50)));
    }
 
    // ---- a passing assertion must not format values
 
    public record Ring(int Id)
    {
        public Ring? Next { get; set; }
    }
 
    [Fact]
    public void CyclicEqualRecords_Pass()
    {
        var a1 = new Ring(1); var a2 = new Ring(2); a1.Next = a2; a2.Next = a1;
        var b1 = new Ring(1); var b2 = new Ring(2); b1.Next = b2; b2.Next = b1;
 
        a1.Should().BeEquivalentTo(b1);
    }
 
    public class Explosive
    {
        public int V { get; set; }
        public override string ToString() => throw new InvalidOperationException("do not format me");
    }
 
    [Fact]
    public void ValuesWhoseToStringThrows_DoNotBreakAPassingAssertion()
    {
        new Explosive { V = 1 }.Should().BeEquivalentTo(new Explosive { V = 1 });
        new[] { new Explosive { V = 1 } }.Should().BeEquivalentTo(new[] { new Explosive { V = 1 } }, _ => { });
    }
 
    [Fact]
    public void ValuesWhoseToStringThrows_StillProduceAFailureMessage()
    {
        var message = Fail(() => new Explosive { V = 1 }.Should().BeEquivalentTo(new Explosive { V = 2 }));
 
        Assert.Contains("V", message);
    }
 
    [Fact]
    public void ASelfContainingList_DoesNotOverflowTheStack_WhenFormatted()
    {
        var self = new List<object>();
        self.Add(self);
 
        var message = Fail(() => ((object)self).Should().BeEquivalentTo(new List<object> { 1 }));
 
        Assert.NotEmpty(message);
    }
 
    // ---- exclusion of dictionary entries
 
    [Fact]
    public void ExcludingAnyEntry_AlsoCoversUnexpectedKeys()
    {
        var actual = new { Q = new Dictionary<string, int> { ["a"] = 1, ["b"] = 1 } };
        var expected = new { Q = new Dictionary<string, int> { ["a"] = 9 } };
 
        Eq(actual, expected, o => o.Excluding("Q[]"));
    }
 
    // ---- enum Be keeps accepting an object
 
    [Fact]
    public void EnumBe_AcceptsAnObjectExpectation()
    {
        object expected = DayOfWeek.Monday;
 
        DayOfWeek.Monday.Should().Be(expected);
        Fail(() => DayOfWeek.Tuesday.Should().Be(expected));
        DayOfWeek.Monday.Should().NotBe((object)DayOfWeek.Tuesday);
    }
}
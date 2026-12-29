using System.Text.RegularExpressions;
using Transitio.Assertions;
 
namespace Transitio.Assertions.Tests;
 
public class AssertionAdditionsTests
{
    [Flags] public enum Perms { None = 0, Read = 1, Write = 2, Both = Read | Write }
    public enum Level { Low, High }
 
    private static string Fail(Action act) => Assert.Throws<AssertionException>(act).Message;
 
    // ---- strings
 
    [Fact]
    public void String_BeEquivalentTo_IgnoresCase()
    {
        "Hello".Should().BeEquivalentTo("hELLO");
        ((string?)null).Should().BeEquivalentTo(null);
        Assert.Contains("equivalent to \"x\"", Fail(() => "y".Should().BeEquivalentTo("x", "names")));
        Fail(() => ((string?)null).Should().BeEquivalentTo("x"));
    }
 
    [Fact]
    public void String_ComparisonOverloads()
    {
        "Hello World".Should().Contain("WORLD", StringComparison.OrdinalIgnoreCase)
            .And.StartWith("HELLO", StringComparison.OrdinalIgnoreCase)
            .And.EndWith("WORLD", StringComparison.OrdinalIgnoreCase);
        Fail(() => "Hello".Should().Contain("ELL", StringComparison.Ordinal));
        Fail(() => "Hello".Should().StartWith("ELL", StringComparison.OrdinalIgnoreCase));
        Fail(() => "Hello".Should().EndWith("ELL", StringComparison.OrdinalIgnoreCase));
        Fail(() => ((string?)null).Should().Contain("a", StringComparison.Ordinal));
        Assert.Throws<ArgumentNullException>(() => "a".Should().Contain(null!, StringComparison.Ordinal));
    }
 
    [Fact]
    public void String_ContainAll_ContainAny()
    {
        "alpha beta gamma".Should().ContainAll("alpha", "gamma").And.ContainAny("zzz", "beta");
        var message = Fail(() => "alpha".Should().ContainAll("alpha", "beta", "gamma"));
        Assert.Contains("did not contain {\"beta\", \"gamma\"}", message);
        Fail(() => "alpha".Should().ContainAny("x", "y"));
        Fail(() => ((string?)null).Should().ContainAll("a"));
        Fail(() => ((string?)null).Should().ContainAny("a"));
        "abc".Should().ContainAll(new List<string> { "a", "c" }, "both letters");
        Assert.Throws<ArgumentException>(() => "a".Should().ContainAll("a", null!));
        Assert.Throws<ArgumentNullException>(() => "a".Should().ContainAny((string[])null!));
    }
 
    [Fact]
    public void String_ContainAll_WithNoValues_Passes()
        => "a".Should().ContainAll(Array.Empty<string>());
 
    [Fact]
    public void String_MatchRegex()
    {
        "order-123".Should().MatchRegex(@"^order-\d+$").And.MatchRegex(new Regex("ORDER", RegexOptions.IgnoreCase));
        Assert.Contains("regular expression", Fail(() => "order-x".Should().MatchRegex(@"^order-\d+$", "ids are numeric")));
        Fail(() => ((string?)null).Should().MatchRegex(".*"));
        Assert.Throws<ArgumentNullException>(() => "a".Should().MatchRegex((string)null!));
        Assert.Throws<ArgumentNullException>(() => "a".Should().MatchRegex((Regex)null!));
    }
 
    [Fact]
    public void String_BeOneOf()
    {
        "b".Should().BeOneOf("a", "b");
        "b".Should().BeOneOf(new List<string?> { "a", "b" }, "listed");
        ((string?)null).Should().BeOneOf("a", null);
        Assert.Contains("one of {\"a\", \"b\"}", Fail(() => "c".Should().BeOneOf("a", "b")));
        Fail(() => "B".Should().BeOneOf("a", "b"));
        Assert.Throws<ArgumentNullException>(() => "a".Should().BeOneOf((string?[])null!));
    }
 
    // ---- BeOneOf on object / comparables
 
    [Fact]
    public void Object_BeOneOf()
    {
        ((object)2).Should().BeOneOf(1, 2, 3);
        var o = new object();
        o.Should().BeOneOf(1, o).And.NotBeNull();
    }
 
    [Fact]
    public void Object_BeOneOf_Fails_WithTheList()
    {
        Assert.Contains("one of {1, 2}", Fail(() => ((object)3).Should().BeOneOf(1, 2)));
        ((object?)null).Should().BeOneOf(1, null);
    }
 
    [Fact]
    public void Numeric_And_Comparable_BeOneOf()
    {
        5.Should().BeOneOf(1, 5).And.BePositive();
        5.Should().BeOneOf(new[] { 1, 5 });
        5.Should().BeOneOf(new List<int> { 5 }, "listed");
        new DateTime(2026, 1, 1).Should().BeOneOf(new DateTime(2026, 1, 1), DateTime.MaxValue);
        Assert.Contains("one of {1, 2}", Fail(() => 5.Should().BeOneOf(1, 2)));
        Fail(() => ((int?)null).Should().BeOneOf(1, 2));
        Assert.Throws<ArgumentNullException>(() => 5.Should().BeOneOf((int[])null!));
    }
 
    // ---- enums
 
    [Fact]
    public void Enum_Be_NotBe_BeOneOf()
    {
        Level.High.Should().Be(Level.High).And.NotBe(Level.Low).And.BeOneOf(Level.Low, Level.High);
        Assert.Contains("to be Low", Fail(() => Level.High.Should().Be(Level.Low)));
        Assert.Contains("not to be High", Fail(() => Level.High.Should().NotBe(Level.High)));
        Assert.Contains("one of {Low}", Fail(() => Level.High.Should().BeOneOf(Level.Low)));
        Level.High.Should().BeOneOf(new List<Level> { Level.High }, "in the list");
        Fail(() => ((Level?)null).Should().BeOneOf(Level.Low));
        Assert.Throws<ArgumentNullException>(() => Level.Low.Should().BeOneOf((Level[])null!));
    }
 
    [Fact]
    public void Enum_Nullable_Handling()
    {
        Level? none = null;
        none.Should().BeNull().And.Be(null);
        Level? some = Level.Low;
        some.Should().NotBeNull().And.Be(Level.Low);
        Fail(() => none.Should().NotBeNull());
        Fail(() => some.Should().BeNull());
        Fail(() => none.Should().Be(Level.Low));
        none.Should().NotBe(Level.Low);
    }
 
    [Fact]
    public void Enum_Flags()
    {
        (Perms.Read | Perms.Write).Should().HaveFlag(Perms.Read).And.HaveFlag(Perms.Both).And.NotHaveFlag(Perms.None == 0 ? (Perms)4 : Perms.None);
        Assert.Contains("to have flag Write", Fail(() => Perms.Read.Should().HaveFlag(Perms.Write)));
        Assert.Contains("not to have flag Read", Fail(() => Perms.Both.Should().NotHaveFlag(Perms.Read)));
        Perms.Read.Should().NotHaveFlag(Perms.Both);   // not ALL bits of Both
        Fail(() => ((Perms?)null).Should().HaveFlag(Perms.Read));
        ((Perms?)null).Should().NotHaveFlag(Perms.Read);
    }
 
    [Fact]
    public void Enum_BeDefined()
    {
        Level.Low.Should().BeDefined();
        Assert.Contains("defined", Fail(() => ((Level)42).Should().BeDefined("range check")));
        Fail(() => ((Level?)null).Should().BeDefined());
    }
 
    [Fact]
    public void Enum_KeepsTheCommonObjectAssertions()
    {
        Level.Low.Should().BeOfType<Level>().And.NotBeOfType<int>().And.BeAssignableTo<Enum>().And.BeAssignableTo<object>().And.Match(l => l == Level.Low);
        Level.Low.Should().BeOfType(typeof(Level)).And.NotBeNull();
        Fail(() => Level.Low.Should().BeOfType<Perms>());
        Fail(() => Level.Low.Should().NotBeOfType<Level>());
        Fail(() => Level.Low.Should().BeAssignableTo<string>());
        Fail(() => Level.Low.Should().Match(l => l == Level.High));
        Fail(() => ((Level?)null).Should().Match(l => true));
        Fail(() => ((Level?)null).Should().BeOfType<Level>());
        ((Level?)null).Should().NotBeOfType<Level>();
        Assert.Throws<ArgumentNullException>(() => Level.Low.Should().BeOfType(null!));
        Assert.Throws<ArgumentNullException>(() => Level.Low.Should().Match(null!));
    }
}
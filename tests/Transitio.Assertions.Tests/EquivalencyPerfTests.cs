using System.Diagnostics;
using Transitio.Assertions;
 
namespace Transitio.Assertions.Tests;
 
public class EquivalencyPerfTests
{
    public record Row(int Id, string Name);
 
    [Fact]
    public void ReversedThousandItemCollection_FinishesQuickly()
    {
        var expected = Enumerable.Range(0, 1000).Select(i => new Row(i, "n" + i)).ToList();
        var actual = Enumerable.Range(0, 1000).Select(i => new Row(999 - i, "n" + (999 - i))).ToList();
 
        var timer = Stopwatch.StartNew();
        actual.Should().BeEquivalentTo(expected, _ => { });
        timer.Stop();
 
        Assert.True(timer.ElapsedMilliseconds < 5000, $"took {timer.ElapsedMilliseconds} ms");
    }
}
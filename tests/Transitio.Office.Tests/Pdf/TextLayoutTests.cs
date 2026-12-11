namespace Transitio.Office.Tests;
 
public class TextLayoutTests
{
    [Fact]
    public void Wrap_EmptyString_ReturnsNoLines()
        => Assert.Empty(TextLayout.Wrap("", PdfStandardFont.Helvetica, 12, 100));
 
    [Fact]
    public void Wrap_ShortTextFittingOneLine_ReturnsSingleLine()
    {
        var lines = TextLayout.Wrap("Hello world", PdfStandardFont.Helvetica, 12, 1000);
        Assert.Equal(new[] { "Hello world" }, lines);
    }
 
    [Fact]
    public void Wrap_MultipleShortWords_FillsLineToWidth()
    {
        // Narrow width forces a wrap after a small number of words, but each produced line
        // must still fit within maxWidth.
        var lines = TextLayout.Wrap("one two three four five six seven eight", PdfStandardFont.Helvetica, 12, 60);
 
        Assert.True(lines.Count > 1);
        foreach (var line in lines)
            Assert.True(StandardFonts.MeasureWidth(line, PdfStandardFont.Helvetica, 12) <= 60 || line.Split(' ').Length == 1);
    }
 
    [Theory]
    [InlineData("one\ntwo")]
    [InlineData("one\r\ntwo")]   // Windows line endings are one break, not two
    [InlineData("one\rtwo")]
    public void Wrap_NewlineIsAHardLineBreak(string text)
        => Assert.Equal(new[] { "one", "two" }, TextLayout.Wrap(text, PdfStandardFont.Helvetica, 12, 1000));
 
    [Fact]
    public void Wrap_BlankLineBetweenParagraphs_IsKeptAsAnEmptyLine()
        => Assert.Equal(new[] { "a", "", "b" }, TextLayout.Wrap("a\n\nb", PdfStandardFont.Helvetica, 12, 1000));
 
    [Fact]
    public void Wrap_EachLineBetweenNewlinesIsWrappedOnItsOwn()
    {
        var lines = TextLayout.Wrap("one two three four five six\nshort", PdfStandardFont.Helvetica, 12, 60);
 
        Assert.True(lines.Count > 2);
        Assert.Equal("short", lines[^1]); // the text after the break starts a fresh line, not appended to the wrapped one
    }
 
    [Fact]
    public void Wrap_LongWordWiderThanMaxWidth_KeptOnOwnLineUnbroken()
    {
        var longWord = new string('W', 50);
        var lines = TextLayout.Wrap(longWord, PdfStandardFont.Helvetica, 12, 10);
 
        Assert.Single(lines);
        Assert.Equal(longWord, lines[0]);
    }
}
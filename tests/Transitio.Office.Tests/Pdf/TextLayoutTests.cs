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
 
    [Fact]
    public void Wrap_LongWordWiderThanMaxWidth_KeptOnOwnLineUnbroken()
    {
        var longWord = new string('W', 50);
        var lines = TextLayout.Wrap(longWord, PdfStandardFont.Helvetica, 12, 10);
 
        Assert.Single(lines);
        Assert.Equal(longWord, lines[0]);
    }
}
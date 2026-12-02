namespace Transitio.Office.Tests;
 
public class StandardFontsTests
{
    [Theory]
    [InlineData(' ', 278)]
    [InlineData('M', 833)]
    [InlineData('i', 222)]
    public void GetGlyphWidth_Helvetica_MatchesPublishedAfmValue(char c, int expectedWidth)
        => Assert.Equal(expectedWidth, StandardFonts.GetGlyphWidth(PdfStandardFont.Helvetica, c));
 
    [Theory]
    [InlineData(' ', 250)]
    [InlineData('M', 889)]
    public void GetGlyphWidth_TimesRoman_MatchesPublishedAfmValue(char c, int expectedWidth)
        => Assert.Equal(expectedWidth, StandardFonts.GetGlyphWidth(PdfStandardFont.TimesRoman, c));
 
    [Theory]
    [InlineData('a')]
    [InlineData('M')]
    [InlineData(' ')]
    public void GetGlyphWidth_Courier_IsAlwaysFixedPitch(char c)
        => Assert.Equal(600, StandardFonts.GetGlyphWidth(PdfStandardFont.Courier, c));
 
    [Fact]
    public void MeasureWidth_KnownText_SumsGlyphWidths()
    {
        // "AA" in Helvetica: 667 + 667 = 1334 thousandths of an em, at 12pt => 1334/1000*12
        var width = StandardFonts.MeasureWidth("AA", PdfStandardFont.Helvetica, 12);
        Assert.Equal(1334.0 / 1000.0 * 12, width, precision: 6);
    }
 
    [Fact]
    public void BaseFontName_EachStandardFont_ReturnsDistinctName()
    {
        var names = Enum.GetValues<PdfStandardFont>().Select(StandardFonts.BaseFontName).ToList();
        Assert.Equal(names.Count, names.Distinct().Count());
    }
}
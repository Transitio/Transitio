using System.Globalization;
using System.Text.RegularExpressions;
using static Transitio.Office.Tests.PdfTestHelpers;
 
namespace Transitio.Office.Tests;
 
public class PdfLayoutTests
{
    private const double Tolerance = 0.001;
 
    // --- headers and footers ----------------------------------------------------------------
 
    [Fact]
    public void SetFooter_SubstitutesPageNumberAndCountOnEveryPage()
    {
        var pdf = Save(new PdfDocumentBuilder()
            .AddPage(p => p.AddText("one", 72, 700))
            .AddPage(p => p.AddText("two", 72, 700))
            .AddPage(p => p.AddText("three", 72, 700))
            .SetFooter("Page {page} of {pages}"));
 
        var footers = ContentStreams(pdf).Select(c => TextOps(c).Last().Text).ToList();
        Assert.Equal(new[] { "Page 1 of 3", "Page 2 of 3", "Page 3 of 3" }, footers);
    }
 
    [Fact]
    public void SetHeaderAndFooter_AreDrawnAfterThePageContent_AtTheDocumentedPositions()
    {
        var pdf = Save(new PdfDocumentBuilder()
            .AddPage(p => p.AddText("body", 72, 500))
            .SetHeader("Head")
            .SetFooter("Foot"));
 
        var ops = TextOps(ContentStreams(pdf).Single());
        Assert.Equal(new[] { "body", "Head", "Foot" }, ops.Select(o => o.Text));
        Assert.Equal(792 - 36 - 10, ops[1].Y, Tolerance); // 36 below the top edge, default size 10
        Assert.Equal(36, ops[2].Y, Tolerance);            // 36 above the bottom edge
        Assert.Equal(10, ops[1].Size);
    }
 
    [Theory]
    [InlineData(PdfTextAlignment.Left)]
    [InlineData(PdfTextAlignment.Center)]
    [InlineData(PdfTextAlignment.Right)]
    public void SetFooter_AlignmentPlacesTheTextRelativeToThePageAndItsInsetMargin(PdfTextAlignment alignment)
    {
        const string text = "Confidential";
        var pdf = Save(new PdfDocumentBuilder().AddPage(p => p.AddRectangle(0, 0, 1, 1)).SetFooter(text, alignment: alignment));
 
        var width = StandardFonts.MeasureWidth(text, PdfStandardFont.Helvetica, 10);
        var expectedX = alignment switch
        {
            PdfTextAlignment.Left => 72,
            PdfTextAlignment.Center => (612 - width) / 2,
            _ => 612 - 72 - width,
        };
        Assert.Equal(expectedX, TextOps(ContentStreams(pdf).Single()).Single().X, Tolerance);
    }
 
    [Fact]
    public void SetFooter_FontIsDeclaredInResources_EvenWhenNoPageUsesIt()
    {
        var pdf = Save(new PdfDocumentBuilder()
            .AddPage(p => p.AddRectangle(0, 0, 10, 10)) // no text at all on the page itself
            .SetFooter("x", new PdfTextStyle { Font = PdfStandardFont.TimesBold }));
 
        Assert.Contains("/Font << /Times-Bold ", AsText(pdf));
        AssertStructurallyValid(pdf);
    }
 
    [Fact]
    public void SetFooter_UsesTheStyleAsItWasWhenSet_NotAsItIsAtSaveTime()
    {
        var style = new PdfTextStyle { FontSize = 8 };
        var builder = new PdfDocumentBuilder().AddPage(p => p.AddRectangle(0, 0, 1, 1)).SetFooter("x", style);
 
        style.FontSize = 40;
 
        Assert.Equal(8, TextOps(ContentStreams(Save(builder)).Single()).Single().Size);
    }
 
    [Fact]
    public void SetFooter_TextWithParenthesesIsEscaped()
    {
        var pdf = Save(new PdfDocumentBuilder().AddPage(p => p.AddRectangle(0, 0, 1, 1)).SetFooter("(c) 2026"));
 
        Assert.Contains(@"(\(c\) 2026) Tj", ContentStreams(pdf).Single());
    }
 
    [Fact]
    public void SetHeaderAndFooter_NullText_Throws()
    {
        var builder = new PdfDocumentBuilder();
        Assert.Throws<ArgumentNullException>(() => builder.SetHeader(null!));
        Assert.Throws<ArgumentNullException>(() => builder.SetFooter(null!));
    }
 
    // --- hyperlinks -------------------------------------------------------------------------
 
    [Fact]
    public void AddLink_DrawsUnderlinedBlueText_AndAddsAClickableLinkAnnotation()
    {
        var pdf = Save(new PdfDocumentBuilder().AddPage(p => p.AddLink("Docs", 100, 700, "https://example.com/docs")));
 
        var content = ContentStreams(pdf).Single();
        Assert.Equal("Docs", TextOps(content).Single().Text);
        Assert.Contains("0.0196 0.3882 0.7569 rg", content); // link blue text fill
        Assert.Contains("0.0196 0.3882 0.7569 RG", content); // and underline stroke
        Assert.Contains(" m\n", content);                     // the underline segment
 
        var annotation = Assert.Single(DictionariesContaining(pdf, "/Subtype /Link"));
        Assert.Contains("/A << /S /URI /URI (https://example.com/docs) >>", annotation);
        Assert.Contains("/Border [0 0 0]", annotation);
 
        var page = Assert.Single(PageDictionaries(pdf));
        Assert.Matches(@"/Annots \[\d+ 0 R\]", page);
        AssertStructurallyValid(pdf);
    }
 
    [Fact]
    public void AddLink_RectangleSpansTheMeasuredTextWidthAndGlyphHeight()
    {
        var pdf = Save(new PdfDocumentBuilder().AddPage(p => p.AddLink("Docs", 100, 700, "https://example.com")));
 
        var rect = Regex.Match(DictionariesContaining(pdf, "/Subtype /Link").Single(), @"/Rect \[(\S+) (\S+) (\S+) (\S+)\]");
        var values = Enumerable.Range(1, 4).Select(i => double.Parse(rect.Groups[i].Value, CultureInfo.InvariantCulture)).ToArray();
 
        var width = StandardFonts.MeasureWidth("Docs", PdfStandardFont.Helvetica, 12);
        Assert.Equal(100, values[0], Tolerance);
        Assert.Equal(700 - 12 * 0.2, values[1], Tolerance);
        Assert.Equal(100 + width, values[2], Tolerance);
        Assert.Equal(700 - 12 * 0.2 + 12, values[3], Tolerance);
    }
 
    [Fact]
    public void AddLink_WithACustomStyle_UsesItInsteadOfTheDefaultBlue()
    {
        var pdf = Save(new PdfDocumentBuilder().AddPage(p => p.AddLink(
            "x", 10, 10, "https://example.com", new PdfTextStyle { Color = PdfColor.FromRgb(255, 0, 0), FontSize = 20 })));
 
        var content = ContentStreams(pdf).Single();
        Assert.Contains("1 0 0 rg", content);
        Assert.DoesNotContain("0.0196", content);
        Assert.Equal(20, TextOps(content).Single().Size);
    }
 
    [Fact]
    public void AddLinkArea_AddsOnlyTheAnnotation_WithNoDrawing()
    {
        var pdf = Save(new PdfDocumentBuilder().AddPage(p => p.AddRectangle(0, 0, 1, 1).AddLinkArea(50, 60, 200, 30, "mailto:someone@example.com")));
 
        var annotation = Assert.Single(DictionariesContaining(pdf, "/Subtype /Link"));
        Assert.Contains("/Rect [50 60 250 90]", annotation);
        Assert.Contains("(mailto:someone@example.com)", annotation);
        Assert.Empty(TextOps(ContentStreams(pdf).Single())); // nothing was drawn for the link itself
    }
 
    [Fact]
    public void Links_AreTrackedPerPage_AndPagesWithoutLinksHaveNoAnnots()
    {
        var pdf = Save(new PdfDocumentBuilder()
            .AddPage(p => p.AddLink("a", 10, 10, "https://example.com/a").AddLink("b", 10, 40, "https://example.com/b"))
            .AddPage(p => p.AddText("no links here", 10, 10))
            .AddPage(p => p.AddLinkArea(0, 0, 5, 5, "https://example.com/c")));
 
        var pages = PageDictionaries(pdf);
        Assert.Equal(3, pages.Count);
        Assert.Matches(@"/Annots \[\d+ 0 R \d+ 0 R\]", pages[0]);
        Assert.DoesNotContain("/Annots", pages[1]);
        Assert.Matches(@"/Annots \[\d+ 0 R\]", pages[2]);
        Assert.Equal(3, DictionariesContaining(pdf, "/Subtype /Link").Count);
        AssertStructurallyValid(pdf);
    }
 
    [Fact]
    public void AddLink_UrlWithParenthesesAndNonAscii_IsEscapedAndPercentEncodedForPdf()
    {
        var pdf = Save(new PdfDocumentBuilder().AddPage(p => p
            .AddLink("a", 10, 10, "https://example.com/a(b)")
            .AddLink("b", 10, 40, "https://example.com/caf\u00e9")));
 
        var annotations = DictionariesContaining(pdf, "/Subtype /Link");
        Assert.Contains(@"(https://example.com/a\(b\))", annotations[0]);
        Assert.Contains("(https://example.com/caf%C3%A9)", annotations[1]);
        Assert.DoesNotContain("?", annotations[1]); // not turned into '?' by the Latin-1 fallback
    }
 
    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("file:///c:/secret.txt")]
    [InlineData("not a url")]
    [InlineData("")]
    public void AddLink_UnsafeOrInvalidUrl_Throws(string url)
    {
        new PdfDocumentBuilder().AddPage(p =>
        {
            Assert.Throws<ArgumentException>(() => p.AddLink("x", 0, 0, url));
            Assert.Throws<ArgumentException>(() => p.AddLinkArea(0, 0, 10, 10, url));
        });
    }
 
    [Fact]
    public void AddLink_InvalidArguments_Throw()
    {
        new PdfDocumentBuilder().AddPage(p =>
        {
            Assert.Throws<ArgumentNullException>(() => p.AddLink(null!, 0, 0, "https://example.com"));
            Assert.Throws<ArgumentException>(() => p.AddLink("", 0, 0, "https://example.com"));
            Assert.Throws<ArgumentOutOfRangeException>(() => p.AddLinkArea(0, 0, 0, 10, "https://example.com"));
            Assert.Throws<ArgumentOutOfRangeException>(() => p.AddLinkArea(0, 0, 10, -1, "https://example.com"));
            Assert.Throws<ArgumentOutOfRangeException>(() => p.AddLinkArea(0, 0, double.NaN, 10, "https://example.com"));
        });
    }
 
    // --- control characters / multi-line cells ----------------------------------------------
 
    [Theory]
    [InlineData("a\nb", "a b")]
    [InlineData("a\r\nb", "a  b")]   // each control character becomes one space
    [InlineData("a\tb", "a b")]
    [InlineData("a\0b", "a b")]
    public void AddText_ControlCharactersAreShownAsSpaces_NotWrittenRawIntoThePdfString(string text, string expected)
    {
        // A raw newline/NUL inside a PDF string literal is treated as an end-of-line (or dropped)
        // and has no glyph, so the words either side of it would be silently glued together.
        var pdf = Save(new PdfDocumentBuilder().AddPage(p => p.AddText(text, 10, 10)));
 
        var content = ContentStreams(pdf).Single();
        Assert.Equal(expected, TextOps(content).Single().Text);
        Assert.DoesNotContain(content, ch => ch is '\0' or '\t');
    }
 
    [Fact]
    public void AutoRowHeight_CellWithNewlines_GetsOneLinePerBreakAndAMatchingRowHeight()
    {
        double bottom = 0;
        var pdf = Save(new PdfDocumentBuilder().AddPage(p => bottom = p.AddTable(new PdfTableOptions
        {
            X = 72, Y = 700, AutoRowHeight = true,
            ColumnWidths = new double[] { 200 },
            Rows = new[] { new[] { "one\ntwo\nthree" } },
        })));
 
        Assert.Equal(new[] { "one", "two", "three" }, TextOps(ContentStreams(pdf).Single()).Select(o => o.Text));
        Assert.Equal(700 - (3 * 14.4 + 8), bottom, Tolerance);
    }
 
    // --- auto row height --------------------------------------------------------------------
 
    [Fact]
    public void AutoRowHeight_WrapsLongCellsAndGrowsTheRowToFitThem()
    {
        var longText = string.Join(" ", Enumerable.Repeat("word", 30));
        double bottom = 0;
        var pdf = Save(new PdfDocumentBuilder().AddPage(p => bottom = p.AddTable(new PdfTableOptions
        {
            X = 72, Y = 700, AutoRowHeight = true,
            ColumnWidths = new double[] { 100, 100 },
            Rows = new[] { new[] { "short", longText } },
        })));
 
        var lines = TextLayout.Wrap(longText, PdfStandardFont.Helvetica, 12, 100 - 2 * 4);
        Assert.True(lines.Count > 3);
        Assert.Equal(700 - (lines.Count * 14.4 + 8), bottom, Tolerance);
 
        var ops = TextOps(ContentStreams(pdf).Single());
        Assert.Equal(1 + lines.Count, ops.Count);
        Assert.Equal(700 - 4 - 12, ops[0].Y, Tolerance);                  // first line hangs from the top padding
        Assert.Equal(700 - 4 - 12 - 14.4, ops[2].Y, Tolerance);           // wrapped lines step down by the line height
        Assert.Equal(72 + 4, ops[0].X, Tolerance);                              // first column: left edge + padding
        Assert.All(ops.Skip(1), op => Assert.Equal(72 + 100 + 4, op.X, Tolerance)); // every wrapped line of column two
    }
 
    [Fact]
    public void AutoRowHeight_RowHeightIsTheMinimum_ForShortCells()
    {
        double bottom = 0;
        Save(new PdfDocumentBuilder().AddPage(p => bottom = p.AddTable(new PdfTableOptions
        {
            X = 72, Y = 700, AutoRowHeight = true, RowHeight = 50,
            ColumnWidths = new double[] { 100 },
            Rows = new[] { new[] { "tiny" }, new[] { "tiny" } },
        })));
 
        Assert.Equal(700 - 100, bottom, Tolerance);
    }
 
    [Fact]
    public void AutoRowHeight_Off_KeepsFixedHeightAndSingleLinePerCell()
    {
        var longText = string.Join(" ", Enumerable.Repeat("word", 30));
        double bottom = 0;
        var pdf = Save(new PdfDocumentBuilder().AddPage(p => bottom = p.AddTable(new PdfTableOptions
        {
            X = 72, Y = 700,
            ColumnWidths = new double[] { 100 },
            Rows = new[] { new[] { longText }, new[] { longText } },
        })));
 
        Assert.Equal(700 - 40, bottom, Tolerance);
        Assert.Equal(2, TextOps(ContentStreams(pdf).Single()).Count);
    }
 
    [Fact]
    public void AutoRowHeight_DrawsOneOutlineAndSeparatorsBetweenRowsAndColumns()
    {
        var pdf = Save(new PdfDocumentBuilder().AddPage(p => p.AddTable(new PdfTableOptions
        {
            X = 72, Y = 700, AutoRowHeight = true,
            ColumnWidths = new double[] { 80, 80, 80 },
            Rows = new[] { new[] { "a", "b", "c" }, new[] { "d", "e", "f" } },
        })));
 
        var content = ContentStreams(pdf).Single();
        Assert.Single(Regex.Matches(content, @" re\n"));
        Assert.Equal(1 + 2, Regex.Matches(content, @" m\n").Count); // (rows - 1) horizontal + (columns - 1) vertical
    }
 
    [Fact]
    public void AutoRowHeight_TableThatNoLongerFits_ThrowsRatherThanClipping()
    {
        var longText = string.Join(" ", Enumerable.Repeat("word", 60));
        new PdfDocumentBuilder().AddPage(p =>
            Assert.Throws<InvalidOperationException>(() => p.AddTable(new PdfTableOptions
            {
                X = 72, Y = 120, AutoRowHeight = true,
                ColumnWidths = new double[] { 100 },
                Rows = new[] { new[] { longText } },
            })));
    }
}
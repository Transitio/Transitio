using static Transitio.Office.Tests.PdfTestHelpers;
 
namespace Transitio.Office.Tests;
 
// Default flow geometry used throughout: Letter (612 x 792) with one-inch margins gives a
// 468 x 648 content area, text is Helvetica 12 with a 14.4-point line box, so a page holds exactly
// 45 lines and the first baseline is 720 - 12 = 708.
public class PdfFlowTests
{
    private const double Tolerance = 0.001;
    private const int LinesPerPage = 45;
 
    // Each word is ~340pt wide, so two never share a 468pt line: n words are exactly n lines.
    private static string Lines(int count)
        => string.Join(" ", Enumerable.Repeat(new string('W', 30), count));
 
    private static List<List<TextOp>> PagesOf(byte[] pdf) => ContentStreams(pdf).Select(TextOps).ToList();
 
    // --- paragraphs and pagination ----------------------------------------------------------
 
    [Fact]
    public void AddFlow_WithNoContent_AddsNoPages()
    {
        var empty = new PdfDocumentBuilder().AddFlow(f => { });
        Assert.Throws<InvalidOperationException>(() => empty.Build());
 
        var pdf = Save(new PdfDocumentBuilder().AddPage(p => p.AddText("manual", 72, 700)).AddFlow(f => { }));
        Assert.Single(ContentStreams(pdf));
    }
 
    [Fact]
    public void AddParagraph_PlacesTheFirstLineAtTheTopLeftOfTheContentArea()
    {
        var pdf = Save(new PdfDocumentBuilder().AddFlow(f => f.AddParagraph("Hello")));
 
        var op = Assert.Single(PagesOf(pdf).Single());
        Assert.Equal("Hello", op.Text);
        Assert.Equal(72, op.X, Tolerance);
        Assert.Equal(708, op.Y, Tolerance);
    }
 
    [Fact]
    public void AddParagraph_ExactlyAPageOfLines_StaysOnOnePage_OneMoreSpills()
    {
        var full = PagesOf(Save(new PdfDocumentBuilder().AddFlow(f => f.AddParagraph(Lines(LinesPerPage)))));
        Assert.Single(full);
        Assert.Equal(LinesPerPage, full[0].Count);
        Assert.Equal(720 - 12 - 44 * 14.4, full[0][^1].Y, Tolerance); // 45th line's baseline: bottom of the content area
 
        var spilled = PagesOf(Save(new PdfDocumentBuilder().AddFlow(f => f.AddParagraph(Lines(LinesPerPage + 1)))));
        Assert.Equal(2, spilled.Count);
        Assert.Equal(LinesPerPage, spilled[0].Count);
        var onlyLine = Assert.Single(spilled[1]);
        Assert.Equal(708, onlyLine.Y, Tolerance); // the overflow line starts the next page at the top
    }
 
    [Fact]
    public void AddParagraph_LongText_KeepsEveryWordInOrder_AndEveryLineInsideTheMargins()
    {
        var words = Enumerable.Range(1, 600).Select(i => $"word{i}").ToList();
        var pdf = Save(new PdfDocumentBuilder().AddFlow(f => f.AddParagraph(string.Join(" ", words))));
 
        var pages = PagesOf(pdf);
        Assert.True(pages.Count >= 2);
 
        var allOps = pages.SelectMany(p => p).ToList();
        Assert.Equal(words, allOps.SelectMany(o => o.Text.Split(' ')).ToList());
        Assert.All(allOps, op =>
        {
            Assert.Equal(72, op.X, Tolerance);
            Assert.InRange(op.Y, 72 - Tolerance, 720);
        });
        AssertStructurallyValid(pdf);
    }
 
    [Fact]
    public void AddParagraph_SpaceAfterSeparatesFollowingContent()
    {
        var withDefault = PagesOf(Save(new PdfDocumentBuilder().AddFlow(f => f.AddParagraph("a").AddParagraph("b")))).Single();
        var withNone = PagesOf(Save(new PdfDocumentBuilder().AddFlow(f => f.AddParagraph("a", spaceAfter: 0).AddParagraph("b")))).Single();
 
        Assert.Equal(720 - 14.4 - 6 - 12, withDefault[1].Y, Tolerance);
        Assert.Equal(720 - 14.4 - 12, withNone[1].Y, Tolerance);
    }
 
    [Fact]
    public void AddParagraph_NewlinesBreakLines_AndABlankLineLeavesAGapWithoutDrawingAnything()
    {
        var pdf = Save(new PdfDocumentBuilder().AddFlow(f => f.AddParagraph("first\nsecond\n\nfourth")));
 
        var ops = PagesOf(pdf).Single();
        Assert.Equal(new[] { "first", "second", "fourth" }, ops.Select(o => o.Text)); // no empty "() Tj" for the blank line
        Assert.DoesNotContain(ops, op => op.Text.Contains('\n') || op.Text.Contains('\r'));
        Assert.Equal(708, ops[0].Y, Tolerance);
        Assert.Equal(708 - 14.4, ops[1].Y, Tolerance);
        Assert.Equal(708 - 3 * 14.4, ops[2].Y, Tolerance); // the blank line still takes up a line
    }
 
    [Fact]
    public void AddParagraph_StyleControlsFontSizeAndLineHeight()
    {
        var pdf = Save(new PdfDocumentBuilder().AddFlow(f => f.AddParagraph(
            Lines(2), new PdfTextStyle { FontSize = 20, LineHeight = 1.5, Font = PdfStandardFont.CourierBold })));
 
        var ops = PagesOf(pdf).Single();
        Assert.Equal(20, ops[0].Size);
        Assert.Equal("Courier-Bold", ops[0].Font);
        Assert.Equal(ops[0].Y - 30, ops[1].Y, Tolerance); // 20 * 1.5
    }
 
    [Fact]
    public void AddParagraph_EmptyTextAddsNothing_FontTooBigForAPageThrows()
    {
        var pdf = Save(new PdfDocumentBuilder().AddPage(p => p.AddRectangle(0, 0, 1, 1)).AddFlow(f => f.AddParagraph("")));
        Assert.Single(ContentStreams(pdf)); // no page was created for the empty paragraph
 
        Assert.Throws<InvalidOperationException>(() =>
            new PdfDocumentBuilder().AddFlow(f => f.AddParagraph("x", new PdfTextStyle { FontSize = 700 })));
    }
 
    [Fact]
    public void AddParagraph_InvalidArguments_Throw()
    {
        new PdfDocumentBuilder().AddFlow(f =>
        {
            Assert.Throws<ArgumentNullException>(() => f.AddParagraph(null!));
            Assert.Throws<ArgumentOutOfRangeException>(() => f.AddParagraph("x", spaceAfter: -1));
            Assert.Throws<ArgumentOutOfRangeException>(() => f.AddParagraph("x", spaceAfter: double.NaN));
        });
    }
 
    // --- spacing and page breaks ------------------------------------------------------------
 
    [Fact]
    public void AddSpacing_MovesFollowingContentDown_ButIsIgnoredBeforeAnyContent()
    {
        var pdf = Save(new PdfDocumentBuilder().AddFlow(f => f.AddSpacing(100).AddParagraph("a", spaceAfter: 0).AddSpacing(50).AddParagraph("b")));
 
        var ops = PagesOf(pdf).Single();
        Assert.Equal(708, ops[0].Y, Tolerance); // the leading 100pt was ignored
        Assert.Equal(720 - 14.4 - 50 - 12, ops[1].Y, Tolerance);
    }
 
    [Fact]
    public void AddSpacing_ThatRunsPastThePageBottom_IsDroppedAndTheNextContentStartsANewPage()
    {
        var pdf = Save(new PdfDocumentBuilder().AddFlow(f => f.AddParagraph("a").AddSpacing(10_000).AddParagraph("b")));
 
        var pages = PagesOf(pdf);
        Assert.Equal(2, pages.Count);
        Assert.Equal(708, pages[1][0].Y, Tolerance); // not pushed off the page by the leftover spacing
    }
 
    [Fact]
    public void AddPageBreak_StartsANewPage_AndNeverMakesBlankOnes()
    {
        var pdf = Save(new PdfDocumentBuilder().AddFlow(f => f
            .AddPageBreak()                      // before any content: nothing to break
            .AddParagraph("one")
            .AddPageBreak().AddPageBreak()       // doubled: still just one break
            .AddParagraph("two")
            .AddPageBreak()));                   // trailing: no empty page
 
        var pages = PagesOf(pdf);
        Assert.Equal(2, pages.Count);
        Assert.Equal("one", pages[0].Single().Text);
        Assert.Equal("two", pages[1].Single().Text);
    }
 
    // --- page size, margins, mixing, atomicity ----------------------------------------------
 
    [Fact]
    public void AddFlow_CustomSizeAndMargins_AreUsed()
    {
        var pdf = Save(new PdfDocumentBuilder().AddFlow(PdfPageSize.A4, new PdfMargins(40, 50, 40, 60), f => f.AddParagraph("x")));
 
        var op = PagesOf(pdf).Single().Single();
        Assert.Equal(40, op.X, Tolerance);
        Assert.Equal(841.89 - 50 - 12, op.Y, Tolerance);
        Assert.Contains("/MediaBox [0 0 595.28 841.89]", AsText(pdf));
    }
 
    [Fact]
    public void AddFlow_MarginsThatLeaveNoRoom_Throw()
    {
        Assert.Throws<ArgumentException>(() => new PdfDocumentBuilder().AddFlow(PdfPageSize.Letter, new PdfMargins(306, 0, 306, 0), f => { }));
        Assert.Throws<ArgumentException>(() => new PdfDocumentBuilder().AddFlow(PdfPageSize.Letter, new PdfMargins(0, 400, 0, 400), f => { }));
        Assert.Throws<ArgumentNullException>(() => new PdfDocumentBuilder().AddFlow(null!));
    }
 
    [Theory]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void PdfMargins_RejectNegativeAndNonFiniteValues(double value)
        => Assert.Throws<ArgumentOutOfRangeException>(() => new PdfMargins(value));
 
    [Fact]
    public void AddFlow_CanBeMixedWithManualPages_InOrder()
    {
        var pdf = Save(new PdfDocumentBuilder()
            .AddPage(p => p.AddText("first", 72, 700))
            .AddFlow(f => f.AddParagraph("second").AddPageBreak().AddParagraph("third"))
            .AddPage(p => p.AddText("fourth", 72, 700)));
 
        Assert.Equal(new[] { "first", "second", "third", "fourth" }, PagesOf(pdf).Select(p => p[0].Text));
    }
 
    [Fact]
    public void AddFlow_WhenTheCallbackThrows_LeavesNoPartialPagesBehind()
    {
        var builder = new PdfDocumentBuilder();
        Assert.Throws<InvalidOperationException>(() => builder.AddFlow(f =>
        {
            f.AddParagraph(Lines(100)); // several pages worth, already laid out...
            throw new InvalidOperationException("boom");
        }));
 
        Assert.Throws<InvalidOperationException>(() => builder.Build()); // ...but none of them were kept
    }
 
    [Fact]
    public void FlowedDocument_WithFooter_NumbersEveryFlowedPage()
    {
        var pdf = Save(new PdfDocumentBuilder()
            .AddFlow(f => f.AddParagraph(Lines(LinesPerPage * 2 + 5)))
            .SetFooter("Page {page} of {pages}"));
 
        var footers = PagesOf(pdf).Select(page => page.Last().Text).ToList();
        Assert.Equal(new[] { "Page 1 of 3", "Page 2 of 3", "Page 3 of 3" }, footers);
    }
 
    // --- tables -----------------------------------------------------------------------------
 
    [Fact]
    public void AddTable_SmallTable_IsDrawnAtTheCursorWithTextHangingFromEachCell()
    {
        var pdf = Save(new PdfDocumentBuilder().AddFlow(f => f.AddTable(new PdfFlowTableOptions
        {
            ColumnWidths = new double[] { 100, 100 },
            Rows = new[] { new[] { "a", "b" }, new[] { "c", "d" } },
        })));
 
        var ops = PagesOf(pdf).Single();
        Assert.Equal(new[] { "a", "b", "c", "d" }, ops.Select(o => o.Text));
        Assert.Equal(72 + 4, ops[0].X, Tolerance);
        Assert.Equal(72 + 100 + 4, ops[1].X, Tolerance);
        Assert.Equal(720 - 4 - 12, ops[0].Y, Tolerance);
        Assert.Equal(720 - 22.4 - 4 - 12, ops[2].Y, Tolerance); // second row starts one row-height lower
    }
 
    [Fact]
    public void AddTable_ManyRows_ContinuesOnLaterPages_RepeatingTheHeaderRow()
    {
        var rows = new List<IReadOnlyList<string>> { new[] { "HEADER" } };
        rows.AddRange(Enumerable.Range(1, 100).Select(i => (IReadOnlyList<string>)new[] { $"row{i}" }));
 
        var pdf = Save(new PdfDocumentBuilder().AddFlow(f => f.AddTable(new PdfFlowTableOptions
        {
            ColumnWidths = new double[] { 200 },
            Rows = rows,
            HeaderRows = 1,
        })));
 
        var pages = PagesOf(pdf);
        Assert.True(pages.Count >= 3);
        Assert.All(pages, page => Assert.Equal("HEADER", page[0].Text)); // repeated on every page
 
        var bodyRows = pages.SelectMany(page => page.Skip(1)).Select(o => o.Text).ToList();
        Assert.Equal(Enumerable.Range(1, 100).Select(i => $"row{i}"), bodyRows); // each row once, in order
        Assert.All(pages.SelectMany(p => p), op => Assert.InRange(op.Y, 72 - Tolerance, 720));
        AssertStructurallyValid(pdf);
    }
 
    [Fact]
    public void AddTable_WithoutHeaderRows_DoesNotRepeatAnything()
    {
        var rows = Enumerable.Range(1, 100).Select(i => (IReadOnlyList<string>)new[] { $"row{i}" }).ToList();
 
        var pdf = Save(new PdfDocumentBuilder().AddFlow(f => f.AddTable(new PdfFlowTableOptions
        {
            ColumnWidths = new double[] { 200 },
            Rows = rows,
        })));
 
        var pages = PagesOf(pdf);
        Assert.True(pages.Count >= 2);
        Assert.Equal(Enumerable.Range(1, 100).Select(i => $"row{i}"), pages.SelectMany(p => p).Select(o => o.Text));
        Assert.Equal("row1", pages[0][0].Text);
        Assert.NotEqual("row1", pages[1][0].Text);
    }
 
    [Fact]
    public void AddTable_WhenNoRowFitsTheRestOfThePage_MovesWholesaleToANewPage()
    {
        var pdf = Save(new PdfDocumentBuilder().AddFlow(f => f
            .AddParagraph(Lines(LinesPerPage), spaceAfter: 0) // leaves < one row of room
            .AddTable(new PdfFlowTableOptions
            {
                ColumnWidths = new double[] { 100 },
                Rows = new[] { new[] { "H" }, new[] { "r" } },
                HeaderRows = 1,
            })));
 
        var pages = PagesOf(pdf);
        Assert.Equal(2, pages.Count);
        Assert.Equal(new[] { "H", "r" }, pages[1].Select(o => o.Text)); // header once - not duplicated by the move
        Assert.DoesNotContain(pages[0], op => op.Text is "H" or "r");
    }
 
    [Fact]
    public void AddTable_HeaderThatCannotFitTogetherWithABodyRow_MovesWholesale_NeverSplitOrDuplicated()
    {
        // 43 lines leave 28.8pt: room for ONE 22.4pt row, but not the two header rows plus a body
        // row. Placing just the first header row here would strand it, and the continuation page
        // would then repeat the whole header and print the second header row a second time.
        var pdf = Save(new PdfDocumentBuilder().AddFlow(f => f
            .AddParagraph(Lines(43), spaceAfter: 0)
            .AddTable(new PdfFlowTableOptions
            {
                ColumnWidths = new double[] { 100 },
                Rows = new[] { new[] { "H1" }, new[] { "H2" }, new[] { "r1" } },
                HeaderRows = 2,
            })));
 
        var pages = PagesOf(pdf);
        var tableTexts = pages.Select(page => page.Select(o => o.Text).Where(t => t is "H1" or "H2" or "r1").ToList()).ToList();
 
        Assert.Equal(2, pages.Count);
        Assert.Empty(tableTexts[0]);                              // nothing of the table stranded on page 1
        Assert.Equal(new[] { "H1", "H2", "r1" }, tableTexts[1]);  // each exactly once, header first
    }
 
    [Fact]
    public void AddTable_SpaceAfterSeparatesFollowingContent()
    {
        var pdf = Save(new PdfDocumentBuilder().AddFlow(f => f
            .AddTable(new PdfFlowTableOptions { ColumnWidths = new double[] { 100 }, Rows = new[] { new[] { "x" } }, SpaceAfter = 10 })
            .AddParagraph("after")));
 
        var ops = PagesOf(pdf).Single();
        Assert.Equal(720 - 22.4 - 10 - 12, ops.Single(o => o.Text == "after").Y, Tolerance);
    }
 
    [Fact]
    public void AddTable_ARowTallerThanAWholePage_Throws()
    {
        var huge = string.Join(" ", Enumerable.Repeat("word", 5_000));
        new PdfDocumentBuilder().AddFlow(f =>
            Assert.Throws<InvalidOperationException>(() => f.AddTable(new PdfFlowTableOptions
            {
                ColumnWidths = new double[] { 100 },
                Rows = new[] { new[] { huge } },
            })));
    }
 
    [Fact]
    public void AddTable_InvalidOptions_Throw()
    {
        new PdfDocumentBuilder().AddFlow(f =>
        {
            Assert.Throws<ArgumentNullException>(() => f.AddTable(null!));
 
            Assert.Throws<ArgumentException>(() => f.AddTable(Table(new double[] { }, new[] { new[] { "a" } })));
            Assert.Throws<ArgumentException>(() => f.AddTable(Table(new double[] { 100 }, new string[0][])));
            Assert.Throws<ArgumentException>(() => f.AddTable(Table(new double[] { 0 }, new[] { new[] { "a" } })));
            Assert.Throws<ArgumentException>(() => f.AddTable(Table(new double[] { 100, 100 }, new[] { new[] { "a" } }))); // ragged
            Assert.Throws<ArgumentException>(() => f.AddTable(Table(new double[] { 300, 300 }, new[] { new[] { "a", "b" } }))); // wider than 468
            Assert.Throws<ArgumentException>(() => f.AddTable(Table(new double[] { 100 }, new[] { new[] { "a" } }, headerRows: 2)));
            Assert.Throws<ArgumentException>(() => f.AddTable(Table(new double[] { 100 }, new[] { new[] { "a" } }, headerRows: -1)));
            Assert.Throws<ArgumentOutOfRangeException>(() => f.AddTable(Table(new double[] { 100 }, new[] { new[] { "a" } }, padding: -1)));
        });
    }
 
    private static PdfFlowTableOptions Table(double[] widths, IReadOnlyList<string>[] rows, int headerRows = 0, double padding = 4)
        => new() { ColumnWidths = widths, Rows = rows, HeaderRows = headerRows, CellPadding = padding };
 
    // --- images -----------------------------------------------------------------------------
 
    [Fact]
    public void AddImage_UsesItsNaturalSizeAtTheTopLeftOfTheContentArea()
    {
        var png = TestImages.CreatePng(96, 96, withAlpha: false); // 96px at 96 DPI = 72pt
        var pdf = Save(new PdfDocumentBuilder().AddFlow(f => f.AddImage(png)));
 
        Assert.Contains("72 0 0 72 72 648 cm", ContentStreams(pdf).Single()); // bottom edge = 720 - 72
    }
 
    [Fact]
    public void AddImage_LargerThanTheContentArea_IsScaledDownKeepingItsProportions()
    {
        var png = TestImages.CreatePng(4, 4, withAlpha: false);
        var pdf = Save(new PdfDocumentBuilder().AddFlow(f => f.AddImage(png, width: 1000, height: 500)));
 
        // 468 / 1000 = 0.468: 1000x500 becomes 468x234, placed from the top (720 - 234 = 486).
        Assert.Contains("468 0 0 234 72 486 cm", ContentStreams(pdf).Single());
    }
 
    [Fact]
    public void AddImage_ThatDoesNotFitTheRestOfThePage_MovesToTheNextPage()
    {
        var png = TestImages.CreatePng(4, 4, withAlpha: false);
        var pdf = Save(new PdfDocumentBuilder().AddFlow(f => f
            .AddParagraph(Lines(LinesPerPage - 5), spaceAfter: 0) // ~72pt left
            .AddImage(png, width: 100, height: 200)));
 
        var streams = ContentStreams(pdf);
        Assert.Equal(2, streams.Count);
        Assert.DoesNotContain(" Do", streams[0]);
        Assert.Contains("100 0 0 200 72 520 cm", streams[1]);
    }
 
    [Fact]
    public void AddImage_CallerMutatingTheirArrayAfterwards_DoesNotAffectTheOutput()
    {
        var png = TestImages.CreatePng(4, 4, withAlpha: false);
        var builder = new PdfDocumentBuilder().AddFlow(f => f.AddImage(png));
 
        Array.Clear(png);
 
        var pdf = Save(builder); // would throw (unrecognized image) if the builder had kept the caller's array
        Assert.Contains("/Subtype /Image", AsText(pdf));
    }
 
    [Fact]
    public void AddImage_UnrecognizedBytesAndBadSizes_Throw()
    {
        var png = TestImages.CreatePng(4, 4, withAlpha: false);
        new PdfDocumentBuilder().AddFlow(f =>
        {
            Assert.Throws<NotSupportedException>(() => f.AddImage(new byte[] { 1, 2, 3 }));
            Assert.Throws<ArgumentNullException>(() => f.AddImage((byte[])null!));
            Assert.Throws<ArgumentOutOfRangeException>(() => f.AddImage(png, width: 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => f.AddImage(png, height: -5));
        });
    }
}
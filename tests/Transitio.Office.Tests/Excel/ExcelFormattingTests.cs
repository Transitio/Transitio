using System.IO.Compression;
using System.Xml.Linq;
 
namespace Transitio.Office.Tests;
 
public class ExcelFormattingTests
{
    private static readonly XNamespace Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
 
    // --- styles.xml structure ---------------------------------------------------------------
 
    [Fact]
    public void Build_AlwaysWritesStylesPartWithRelationshipAndContentType()
    {
        var bytes = Build(s => s.SetCell(1, 1, "x"));
 
        using var archive = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        Assert.NotNull(archive.GetEntry("xl/styles.xml"));
 
        var ct = XNamespace.Get("http://schemas.openxmlformats.org/package/2006/content-types");
        Assert.Contains(Load(bytes, "[Content_Types].xml").Descendants(ct + "Override"),
            o => o.Attribute("PartName")!.Value == "/xl/styles.xml"
              && o.Attribute("ContentType")!.Value == "application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml");
 
        var rel = XNamespace.Get("http://schemas.openxmlformats.org/package/2006/relationships");
        Assert.Contains(Load(bytes, "xl/_rels/workbook.xml.rels").Descendants(rel + "Relationship"),
            r => r.Attribute("Target")!.Value == "styles.xml"
              && r.Attribute("Type")!.Value == "http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles");
    }
 
    [Fact]
    public void Styles_WithNoFormatting_StillHasTheMandatoryDefaults()
    {
        var styles = Load(Build(s => s.SetCell(1, 1, "x")), "xl/styles.xml");
 
        Assert.Single(styles.Descendants(Main + "fonts").Single().Elements(Main + "font"));
        var fills = styles.Descendants(Main + "fills").Single().Elements(Main + "fill").ToList();
        Assert.Equal(2, fills.Count);
        Assert.Equal("none", fills[0].Element(Main + "patternFill")!.Attribute("patternType")!.Value);
        Assert.Equal("gray125", fills[1].Element(Main + "patternFill")!.Attribute("patternType")!.Value);
        Assert.Single(styles.Descendants(Main + "borders").Single().Elements(Main + "border"));
        Assert.Single(styles.Descendants(Main + "cellXfs").Single().Elements(Main + "xf"));
        Assert.Null(styles.Descendants(Main + "numFmts").FirstOrDefault()); // nothing custom to declare
    }
 
    [Fact]
    public void Styles_ChildrenAreInSchemaOrder_AndCountAttributesMatch()
    {
        var bytes = Build(s => s
            .SetCell(1, 1, "x")
            .SetStyle(1, 1, st => st.SetBold().SetFill("FFFF00").SetBorders().SetNumberFormat("0.0000")));
 
        var root = Load(bytes, "xl/styles.xml").Root!;
        Assert.Equal(
            new[] { "numFmts", "fonts", "fills", "borders", "cellStyleXfs", "cellXfs", "cellStyles" },
            root.Elements().Select(e => e.Name.LocalName));
 
        foreach (var table in root.Elements())
            Assert.Equal(table.Elements().Count().ToString(), table.Attribute("count")!.Value);
    }
 
    [Fact]
    public void SetStyle_Bold_AddsABoldFontAndTheCellReferencesIt()
    {
        var bytes = Build(s => s.SetCell(1, 1, "x").SetStyle(1, 1, st => st.SetBold()));
 
        var styles = Load(bytes, "xl/styles.xml");
        var xf = XfFor(bytes, styles, "A1");
        var font = styles.Descendants(Main + "fonts").Single().Elements(Main + "font").ElementAt(int.Parse(xf.Attribute("fontId")!.Value));
        Assert.NotNull(font.Element(Main + "b"));
        Assert.Equal("1", xf.Attribute("applyFont")!.Value);
    }
 
    [Fact]
    public void SetStyle_FontSizeAndColor_AreWrittenInConventionalChildOrder()
    {
        var bytes = Build(s => s.SetCell(1, 1, "x").SetStyle(1, 1, st => st.SetBold().SetItalic().SetFontSize(14).SetFontColor("#ff0000")));
 
        var styles = Load(bytes, "xl/styles.xml");
        var xf = XfFor(bytes, styles, "A1");
        var font = styles.Descendants(Main + "fonts").Single().Elements(Main + "font").ElementAt(int.Parse(xf.Attribute("fontId")!.Value));
 
        Assert.Equal(new[] { "b", "i", "sz", "color", "name", "family" }, font.Elements().Select(e => e.Name.LocalName));
        Assert.Equal("14", font.Element(Main + "sz")!.Attribute("val")!.Value);
        Assert.Equal("FFFF0000", font.Element(Main + "color")!.Attribute("rgb")!.Value); // '#' stripped, ARGB, upper-cased
    }
 
    [Fact]
    public void SetStyle_Fill_WritesSolidPatternFillAfterTheTwoReservedFills()
    {
        var bytes = Build(s => s.SetCell(1, 1, "x").SetStyle(1, 1, st => st.SetFill("#00ff00")));
 
        var styles = Load(bytes, "xl/styles.xml");
        var xf = XfFor(bytes, styles, "A1");
        Assert.Equal("2", xf.Attribute("fillId")!.Value);
 
        var fill = styles.Descendants(Main + "fills").Single().Elements(Main + "fill").ElementAt(2);
        var pattern = fill.Element(Main + "patternFill")!;
        Assert.Equal("solid", pattern.Attribute("patternType")!.Value);
        Assert.Equal("FF00FF00", pattern.Element(Main + "fgColor")!.Attribute("rgb")!.Value);
    }
 
    [Fact]
    public void SetStyle_Borders_AddsAThinFourSidedBorder()
    {
        var bytes = Build(s => s.SetCell(1, 1, "x").SetStyle(1, 1, st => st.SetBorders()));
 
        var styles = Load(bytes, "xl/styles.xml");
        var xf = XfFor(bytes, styles, "A1");
        Assert.Equal("1", xf.Attribute("borderId")!.Value);
 
        var border = styles.Descendants(Main + "borders").Single().Elements(Main + "border").ElementAt(1);
        Assert.Equal(new[] { "left", "right", "top", "bottom", "diagonal" }, border.Elements().Select(e => e.Name.LocalName));
        foreach (var side in new[] { "left", "right", "top", "bottom" })
            Assert.Equal("thin", border.Element(Main + side)!.Attribute("style")!.Value);
    }
 
    [Theory]
    [InlineData("0.00", "2")]
    [InlineData("#,##0", "3")]
    [InlineData("0%", "9")]
    public void SetStyle_BuiltInNumberFormat_UsesBuiltInIdWithoutDeclaringACustomOne(string format, string expectedId)
    {
        var bytes = Build(s => s.SetCell(1, 1, 1).SetStyle(1, 1, st => st.SetNumberFormat(format)));
 
        var styles = Load(bytes, "xl/styles.xml");
        Assert.Equal(expectedId, XfFor(bytes, styles, "A1").Attribute("numFmtId")!.Value);
        Assert.Null(styles.Descendants(Main + "numFmts").FirstOrDefault());
    }
 
    [Fact]
    public void SetStyle_CustomNumberFormat_GetsIdFrom164_AndIsDeduplicated()
    {
        var bytes = Build(s => s
            .SetCell(1, 1, 1).SetCell(2, 1, 2).SetCell(3, 1, 3)
            .SetStyle(1, 1, st => st.SetNumberFormat("0.0000"))
            .SetStyle(2, 1, st => st.SetNumberFormat("0.0000"))
            .SetStyle(3, 1, st => st.SetNumberFormat("0.000%")));
 
        var styles = Load(bytes, "xl/styles.xml");
        var formats = styles.Descendants(Main + "numFmt").ToList();
        Assert.Equal(new[] { "164", "165" }, formats.Select(f => f.Attribute("numFmtId")!.Value));
        Assert.Equal(new[] { "0.0000", "0.000%" }, formats.Select(f => f.Attribute("formatCode")!.Value));
    }
 
    [Fact]
    public void SetStyle_AlignmentAndWrap_AreWrittenAsAnAlignmentChildOfTheXf()
    {
        var bytes = Build(s => s.SetCell(1, 1, "x").SetStyle(1, 1, st => st.SetHorizontalAlignment(ExcelHorizontalAlignment.Center).SetWrapText()));
 
        var xf = XfFor(bytes, Load(bytes, "xl/styles.xml"), "A1");
        var alignment = xf.Element(Main + "alignment")!;
        Assert.Equal("center", alignment.Attribute("horizontal")!.Value);
        Assert.Equal("1", alignment.Attribute("wrapText")!.Value);
        Assert.Equal("1", xf.Attribute("applyAlignment")!.Value);
    }
 
    // --- style assignment -------------------------------------------------------------------
 
    [Fact]
    public void SetStyle_IdenticalStyles_ShareOneCellXf_DifferentStylesDoNot()
    {
        var bytes = Build(s => s
            .SetCell(1, 1, "a").SetCell(2, 1, "b").SetCell(3, 1, "c")
            .SetStyle(1, 1, st => st.SetBold())
            .SetStyle(2, 1, st => st.SetBold())
            .SetStyle(3, 1, st => st.SetItalic()));
 
        var indexes = CellStyleIndexes(bytes, "sheet1");
        Assert.Equal(indexes["A1"], indexes["A2"]);
        Assert.NotEqual(indexes["A1"], indexes["A3"]);
        Assert.Equal(3, Load(bytes, "xl/styles.xml").Descendants(Main + "cellXfs").Single().Elements(Main + "xf").Count()); // default + bold + italic
    }
 
    [Fact]
    public void SetStyle_SameStyleOnTwoSheets_ResolvesToTheSameWorkbookWideIndex()
    {
        var bytes = new ExcelWorkbookBuilder()
            .AddSheet("One", s => s.SetCell(1, 1, "x").SetStyle(1, 1, st => st.SetBold()))
            .AddSheet("Two", s => s.SetCell(1, 1, "y").SetStyle(1, 1, st => st.SetBold()))
            .Build();
 
        Assert.Equal(CellStyleIndexes(bytes, "sheet1")["A1"], CellStyleIndexes(bytes, "sheet2")["A1"]);
    }
 
    [Fact]
    public void SetStyle_CalledTwiceOnTheSameCell_Accumulates()
    {
        var bytes = Build(s => s.SetCell(1, 1, "x")
            .SetStyle(1, 1, st => st.SetBold())
            .SetStyle("A1", st => st.SetItalic()));
 
        var styles = Load(bytes, "xl/styles.xml");
        var xf = XfFor(bytes, styles, "A1");
        var font = styles.Descendants(Main + "fonts").Single().Elements(Main + "font").ElementAt(int.Parse(xf.Attribute("fontId")!.Value));
        Assert.NotNull(font.Element(Main + "b"));
        Assert.NotNull(font.Element(Main + "i"));
    }
 
    [Fact]
    public void SetStyle_OnACellWithNoValue_EmitsAStyledEmptyCell()
    {
        var bytes = Build(s => s.SetStyle(2, 3, st => st.SetFill("FFFF00")));
 
        var cell = Load(bytes, "xl/worksheets/sheet1.xml").Descendants(Main + "c").Single();
        Assert.Equal("C2", cell.Attribute("r")!.Value);
        Assert.NotNull(cell.Attribute("s"));
        Assert.Empty(cell.Elements());
        Assert.Null(cell.Attribute("t"));
    }
 
    [Fact]
    public void SetStyle_Range_StylesEveryCellInIt_AndCornersMayBeGivenInAnyOrder()
    {
        var forward = Build(s => s.SetStyle("A1:C1", st => st.SetBold()));
        var backward = Build(s => s.SetStyle("C1:A1", st => st.SetBold()));
 
        foreach (var bytes in new[] { forward, backward })
        {
            var cells = Load(bytes, "xl/worksheets/sheet1.xml").Descendants(Main + "c").ToList();
            Assert.Equal(new[] { "A1", "B1", "C1" }, cells.Select(c => c.Attribute("r")!.Value));
            Assert.All(cells, c => Assert.NotNull(c.Attribute("s")));
        }
    }
 
    [Fact]
    public void Build_WithNoStyling_WritesNoStyleAttributesAtAll()
    {
        var bytes = Build(s => s.AddRow("a", 1, true));
 
        Assert.All(Load(bytes, "xl/worksheets/sheet1.xml").Descendants(Main + "c"), c => Assert.Null(c.Attribute("s")));
    }
 
    [Fact]
    public void SetStyle_RangeTooLarge_ThrowsRatherThanAllocatingBillionsOfCells()
    {
        new ExcelWorkbookBuilder().AddSheet("Sheet1", s =>
            Assert.Throws<ArgumentException>(() => s.SetStyle("A1:XFD1048576", st => st.SetBold())));
    }
 
    [Theory]
    [InlineData("")]
    [InlineData("A1:B2:C3")]
    [InlineData("not a range")]
    [InlineData("A0:B2")]
    public void SetStyle_InvalidRange_Throws(string range)
    {
        new ExcelWorkbookBuilder().AddSheet("Sheet1", s =>
            Assert.ThrowsAny<Exception>(() => s.SetStyle(range, st => st.SetBold())));
    }
 
    [Fact]
    public void SetStyle_OutOfBoundsCell_ThrowsArgumentOutOfRange()
    {
        new ExcelWorkbookBuilder().AddSheet("Sheet1", s =>
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => s.SetStyle(0, 1, st => st.SetBold()));
            Assert.Throws<ArgumentOutOfRangeException>(() => s.SetStyle(1, 16385, st => st.SetBold()));
            Assert.Throws<ArgumentOutOfRangeException>(() => s.SetStyle("A1:XFE1", st => st.SetBold()));
        });
    }
 
    [Theory]
    [InlineData(0)]
    [InlineData(0.5)]   // Excel's smallest font size is 1
    [InlineData(-1)]
    [InlineData(410)]   // ...and its largest is 409
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void SetFontSize_OutsideExcelsRange_Throws(double points)
        => Assert.Throws<ArgumentOutOfRangeException>(() => new ExcelCellStyle().SetFontSize(points));
 
    [Theory]
    [InlineData(1)]
    [InlineData(409)]
    public void SetFontSize_AtTheLimits_IsAccepted(double points)
        => new ExcelCellStyle().SetFontSize(points);
 
    [Fact]
    public void SetNumberFormat_LongerThanExcelsLimit_Throws_ButTheLimitItselfIsAccepted()
    {
        // Excel rejects (and "repairs") a workbook whose number format code exceeds 255 characters.
        new ExcelCellStyle().SetNumberFormat(new string('0', 255));
        Assert.Throws<ArgumentException>(() => new ExcelCellStyle().SetNumberFormat(new string('0', 256)));
    }
 
    private static byte[] BuildWithDistinctStyles(int count)
        => new ExcelWorkbookBuilder().AddSheet("Sheet1", s =>
        {
            for (var i = 0; i < count; i++)
                s.SetStyle(i + 1, 1, st => st.SetFill($"{i:X6}"));
        }).Build();
 
    [Fact]
    public void Build_WithMoreDistinctCellFormatsThanExcelAllows_Throws_ButTheLimitItselfIsAccepted()
    {
        // Excel allows 64,000 cell formats in total, including the built-in default (xf 0).
        // Beyond that it opens the file with a "repair?" prompt, so fail early with a clear error.
        var atLimit = BuildWithDistinctStyles(63_999);
        Assert.Equal(63_999, Load(atLimit, "xl/styles.xml").Descendants(Main + "cellXfs").Single().Elements(Main + "xf").Count() - 1);
 
        Assert.Throws<InvalidOperationException>(() => BuildWithDistinctStyles(64_000));
    }
 
    [Fact]
    public void SetFormula_LongerThanExcelsLimit_Throws_ButTheLimitItselfIsAccepted()
    {
        // Excel's maximum formula length is 8,192 characters.
        new ExcelWorkbookBuilder().AddSheet("Sheet1", s =>
        {
            s.SetFormula(1, 1, new string('1', 8_192));
            Assert.Throws<ArgumentException>(() => s.SetFormula(2, 1, new string('1', 8_193)));
        });
    }
 
    [Fact]
    public void SetCell_TextLongerThanAnExcelCellCanHold_Throws_ButTheLimitItselfIsAccepted()
    {
        // A cell holds at most 32,767 characters; a longer inline string makes Excel report the file as corrupt.
        new ExcelWorkbookBuilder().AddSheet("Sheet1", s =>
        {
            s.SetCell(1, 1, new string('x', 32_767));
            Assert.Throws<ArgumentException>(() => s.SetCell(2, 1, new string('x', 32_768)));
            Assert.Throws<ArgumentException>(() => s.AddRow(new string('x', 32_768)));
        });
    }
 
    [Theory]
    [InlineData("red")]
    [InlineData("FF00")]
    [InlineData("GGGGGG")]
    public void SetColors_InvalidHex_Throw(string hex)
    {
        Assert.Throws<ArgumentException>(() => new ExcelCellStyle().SetFontColor(hex));
        Assert.Throws<ArgumentException>(() => new ExcelCellStyle().SetFill(hex));
    }
 
    [Fact]
    public void SetNumberFormat_EmptyOrNull_Throws()
    {
        Assert.Throws<ArgumentException>(() => new ExcelCellStyle().SetNumberFormat("  "));
        Assert.Throws<ArgumentNullException>(() => new ExcelCellStyle().SetNumberFormat(null!));
    }
 
    // --- column widths / row heights --------------------------------------------------------
 
    [Fact]
    public void SetColumnWidth_WritesColsBeforeSheetData_WithExcelsStoredWidth()
    {
        var sheet = Load(Build(s => s.SetCell(1, 1, "x").SetColumnWidth(3, 10).SetColumnWidth(1, 20)), "xl/worksheets/sheet1.xml");
 
        Assert.Equal(new[] { "cols", "sheetData" }, sheet.Root!.Elements().Select(e => e.Name.LocalName));
        var cols = sheet.Descendants(Main + "col").ToList();
        Assert.Equal(new[] { "1", "3" }, cols.Select(c => c.Attribute("min")!.Value)); // ascending, whatever the call order
        Assert.Equal("1", cols[0].Attribute("customWidth")!.Value);
        // 10 characters -> (10*7+5)/7 = 10.714..., truncated to 1/256ths = 10.7109375 (Excel's own value)
        Assert.Equal("10.7109375", cols[1].Attribute("width")!.Value);
    }
 
    [Fact]
    public void SetRowHeight_SetsHtAndCustomHeight_EvenOnARowWithNoCells()
    {
        var sheet = Load(Build(s => s.SetCell(1, 1, "x").SetRowHeight(5, 30)), "xl/worksheets/sheet1.xml");
 
        var rows = sheet.Descendants(Main + "row").ToList();
        Assert.Equal(new[] { "1", "5" }, rows.Select(r => r.Attribute("r")!.Value));
        Assert.Null(rows[0].Attribute("ht"));
        Assert.Equal("30", rows[1].Attribute("ht")!.Value);
        Assert.Equal("1", rows[1].Attribute("customHeight")!.Value);
        Assert.Empty(rows[1].Elements());
    }
 
    [Fact]
    public void ColumnWidthAndRowHeight_RejectOutOfRangeValues()
    {
        new ExcelWorkbookBuilder().AddSheet("Sheet1", s =>
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => s.SetColumnWidth(0, 10));
            Assert.Throws<ArgumentOutOfRangeException>(() => s.SetColumnWidth(1, -1));
            Assert.Throws<ArgumentOutOfRangeException>(() => s.SetColumnWidth(1, 256));
            Assert.Throws<ArgumentOutOfRangeException>(() => s.SetColumnWidth(1, double.NaN));
            Assert.Throws<ArgumentOutOfRangeException>(() => s.SetRowHeight(0, 10));
            Assert.Throws<ArgumentOutOfRangeException>(() => s.SetRowHeight(1, 409.6));
            Assert.Throws<ArgumentOutOfRangeException>(() => s.SetRowHeight(1, double.NaN));
        });
    }
 
    // --- merged cells / frozen panes --------------------------------------------------------
 
    [Fact]
    public void MergeCells_WritesMergeCellsAfterSheetData_WithNormalizedReference()
    {
        var sheet = Load(Build(s => s.SetCell(1, 1, "x").MergeCells("C2:A1").MergeCells("E1:F1")), "xl/worksheets/sheet1.xml");
 
        Assert.Equal(new[] { "sheetData", "mergeCells" }, sheet.Root!.Elements().Select(e => e.Name.LocalName));
        var mergeCells = sheet.Descendants(Main + "mergeCells").Single();
        Assert.Equal("2", mergeCells.Attribute("count")!.Value);
        Assert.Equal(new[] { "A1:C2", "E1:F1" }, mergeCells.Elements(Main + "mergeCell").Select(m => m.Attribute("ref")!.Value));
    }
 
    [Fact]
    public void MergeCells_OverlappingASingleCellOrAnExistingMerge_Throws()
    {
        new ExcelWorkbookBuilder().AddSheet("Sheet1", s =>
        {
            Assert.Throws<ArgumentException>(() => s.MergeCells("B2")); // one cell isn't a merge
            s.MergeCells("A1:C3");
            Assert.Throws<ArgumentException>(() => s.MergeCells("C3:D4")); // shares C3
            Assert.Throws<ArgumentException>(() => s.MergeCells("B2:B2")); // single cell again
            s.MergeCells("D1:E3"); // adjacent, not overlapping - fine
        });
    }
 
    [Theory]
    [InlineData(1, 0, "bottomLeft", null, "1", "A2")]
    [InlineData(0, 1, "topRight", "1", null, "B1")]
    [InlineData(2, 3, "bottomRight", "3", "2", "D3")]
    public void FreezePanes_WritesFrozenPaneWithMatchingSplitsAndTopLeftCell(
        int rows, int columns, string activePane, string? xSplit, string? ySplit, string topLeftCell)
    {
        var sheet = Load(Build(s => s.SetCell(1, 1, "x").FreezePanes(rows, columns)), "xl/worksheets/sheet1.xml");
 
        Assert.Equal(new[] { "sheetViews", "sheetData" }, sheet.Root!.Elements().Select(e => e.Name.LocalName));
        var sheetView = sheet.Descendants(Main + "sheetView").Single();
        Assert.Equal("0", sheetView.Attribute("workbookViewId")!.Value);
 
        var pane = sheetView.Element(Main + "pane")!;
        Assert.Equal("frozen", pane.Attribute("state")!.Value);
        Assert.Equal(activePane, pane.Attribute("activePane")!.Value);
        Assert.Equal(xSplit, pane.Attribute("xSplit")?.Value);
        Assert.Equal(ySplit, pane.Attribute("ySplit")?.Value);
        Assert.Equal(topLeftCell, pane.Attribute("topLeftCell")!.Value);
    }
 
    [Fact]
    public void FreezePanes_ZeroAndZero_RemovesTheFreeze()
    {
        var sheet = Load(Build(s => s.SetCell(1, 1, "x").FreezePanes(1, 1).FreezePanes(0, 0)), "xl/worksheets/sheet1.xml");
 
        Assert.Empty(sheet.Descendants(Main + "sheetViews"));
    }
 
    [Fact]
    public void FreezePanes_NegativeOrBeyondLimits_Throws()
    {
        new ExcelWorkbookBuilder().AddSheet("Sheet1", s =>
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => s.FreezePanes(-1, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => s.FreezePanes(0, -1));
            Assert.Throws<ArgumentOutOfRangeException>(() => s.FreezePanes(1_048_576, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => s.FreezePanes(0, 16_384));
        });
    }
 
    [Fact]
    public void Worksheet_WithEveryFeature_KeepsChildrenInSchemaOrder()
    {
        var png = TestImages.CreatePng(4, 4, withAlpha: false);
        var bytes = Build(s => s
            .SetCell(1, 1, "x")
            .AddImage(png, 3, 3)
            .MergeCells("A1:B1")
            .SetColumnWidth(1, 12)
            .FreezePanes(1, 1));
 
        Assert.Equal(
            new[] { "sheetViews", "cols", "sheetData", "mergeCells", "drawing" },
            Load(bytes, "xl/worksheets/sheet1.xml").Root!.Elements().Select(e => e.Name.LocalName));
    }
 
    // --- formulas / workbook ---------------------------------------------------------------
 
    [Fact]
    public void SetFormula_WritesFWithoutLeadingEqualsAndWithoutAValue_AndAsksForRecalcOnOpen()
    {
        var bytes = Build(s => s.SetCell("A1", 1).SetCell("A2", 2).SetFormula("A3", "=SUM(A1:A2)").SetFormula(4, 1, "A1*2"));
 
        var cells = Load(bytes, "xl/worksheets/sheet1.xml").Descendants(Main + "c").ToDictionary(c => c.Attribute("r")!.Value);
        Assert.Equal("SUM(A1:A2)", cells["A3"].Element(Main + "f")!.Value);
        Assert.Null(cells["A3"].Element(Main + "v"));
        Assert.Equal("A1*2", cells["A4"].Element(Main + "f")!.Value);
 
        var workbook = Load(bytes, "xl/workbook.xml");
        Assert.Equal("1", workbook.Descendants(Main + "calcPr").Single().Attribute("fullCalcOnLoad")!.Value);
    }
 
    [Fact]
    public void SetFormula_WithXmlSpecialCharacters_RoundTripsExactly()
    {
        const string formula = "IF(A1<5,\"a & b\",\"c\")";
        var bytes = Build(s => s.SetFormula("A2", formula));
 
        Assert.Equal(formula, Load(bytes, "xl/worksheets/sheet1.xml").Descendants(Main + "f").Single().Value);
    }
 
    [Fact]
    public void SetFormula_EmptyOrNull_Throws()
    {
        new ExcelWorkbookBuilder().AddSheet("Sheet1", s =>
        {
            Assert.Throws<ArgumentException>(() => s.SetFormula(1, 1, "  "));
            Assert.Throws<ArgumentException>(() => s.SetFormula(1, 1, "="));
            Assert.Throws<ArgumentNullException>(() => s.SetFormula(1, 1, null!));
        });
    }
 
    [Fact]
    public void Workbook_ChildrenAreInSchemaOrder_AndCalcPrOnlyAppearsWithFormulas()
    {
        var withFormula = Load(Build(s => s.SetFormula("A1", "1+1")), "xl/workbook.xml");
        var without = Load(Build(s => s.SetCell("A1", 1)), "xl/workbook.xml");
 
        Assert.Equal(new[] { "bookViews", "sheets", "calcPr" }, withFormula.Root!.Elements().Select(e => e.Name.LocalName));
        Assert.Equal(new[] { "bookViews", "sheets" }, without.Root!.Elements().Select(e => e.Name.LocalName));
    }
 
    // --- helpers ----------------------------------------------------------------------------
 
    private static byte[] Build(Action<ExcelSheetBuilder> configure)
        => new ExcelWorkbookBuilder().AddSheet("Sheet1", configure).Build();
 
    private static XDocument Load(byte[] workbookBytes, string entryName)
    {
        using var archive = new ZipArchive(new MemoryStream(workbookBytes), ZipArchiveMode.Read);
        using var stream = archive.GetEntry(entryName)!.Open();
        return XDocument.Load(stream);
    }
 
    private static Dictionary<string, int> CellStyleIndexes(byte[] workbookBytes, string sheetName)
        => Load(workbookBytes, $"xl/worksheets/{sheetName}.xml").Descendants(Main + "c")
            .ToDictionary(c => c.Attribute("r")!.Value, c => int.Parse(c.Attribute("s")?.Value ?? "0"));
 
    private static XElement XfFor(byte[] workbookBytes, XDocument styles, string cellReference)
    {
        var index = CellStyleIndexes(workbookBytes, "sheet1")[cellReference];
        return styles.Descendants(Main + "cellXfs").Single().Elements(Main + "xf").ElementAt(index);
    }
}
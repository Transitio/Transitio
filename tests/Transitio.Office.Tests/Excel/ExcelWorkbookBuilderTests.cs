using System.IO.Compression;
using System.Xml.Linq;
 
namespace Transitio.Office.Tests;
 
public class ExcelWorkbookBuilderTests
{
    private static readonly XNamespace Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
 
    [Fact]
    public void Build_SingleSheet_ProducesZipWithRequiredParts()
    {
        var bytes = new ExcelWorkbookBuilder()
            .AddSheet("Sheet1", s => s.SetCell(1, 1, "Hello"))
            .Build();
 
        using var archive = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        var entryNames = archive.Entries.Select(e => e.FullName).ToHashSet();
 
        Assert.Contains("[Content_Types].xml", entryNames);
        Assert.Contains("_rels/.rels", entryNames);
        Assert.Contains("xl/workbook.xml", entryNames);
        Assert.Contains("xl/_rels/workbook.xml.rels", entryNames);
        Assert.Contains("xl/worksheets/sheet1.xml", entryNames);
    }
 
    [Fact]
    public void SetCell_StringValue_WritesInlineStringCell()
    {
        var bytes = new ExcelWorkbookBuilder()
            .AddSheet("Sheet1", s => s.SetCell(1, 1, "Hello"))
            .Build();
 
        var cell = LoadEntry(bytes, "xl/worksheets/sheet1.xml").Descendants(Main + "c").Single();
 
        Assert.Equal("A1", cell.Attribute("r")!.Value);
        Assert.Equal("inlineStr", cell.Attribute("t")!.Value);
        Assert.Equal("Hello", cell.Element(Main + "is")!.Element(Main + "t")!.Value);
    }
 
    [Fact]
    public void SetCell_NumberValue_WritesValueWithoutTypeAttribute()
    {
        var bytes = new ExcelWorkbookBuilder()
            .AddSheet("Sheet1", s => s.SetCell(1, 2, 42d))
            .Build();
 
        var cell = LoadEntry(bytes, "xl/worksheets/sheet1.xml").Descendants(Main + "c").Single();
 
        Assert.Null(cell.Attribute("t"));
        Assert.Equal("42", cell.Element(Main + "v")!.Value);
    }
 
    [Fact]
    public void SetCell_BoolValue_WritesTAttributeB()
    {
        var bytes = new ExcelWorkbookBuilder()
            .AddSheet("Sheet1", s => s.SetCell(1, 1, true))
            .Build();
 
        var cell = LoadEntry(bytes, "xl/worksheets/sheet1.xml").Descendants(Main + "c").Single();
 
        Assert.Equal("b", cell.Attribute("t")!.Value);
        Assert.Equal("1", cell.Element(Main + "v")!.Value);
    }
 
    [Fact]
    public void SetCell_CellReferenceOverload_SetsSameCellAsRowColumn()
    {
        var bytes = new ExcelWorkbookBuilder()
            .AddSheet("Sheet1", s => s.SetCell("B2", "Hello"))
            .Build();
 
        var cell = LoadEntry(bytes, "xl/worksheets/sheet1.xml").Descendants(Main + "c").Single();
        Assert.Equal("B2", cell.Attribute("r")!.Value);
    }
 
    [Fact]
    public void AddRow_SequentialCalls_IncrementsRowIndex()
    {
        var bytes = new ExcelWorkbookBuilder()
            .AddSheet("Sheet1", s => s.AddRow("a").AddRow("b"))
            .Build();
 
        var refs = LoadEntry(bytes, "xl/worksheets/sheet1.xml")
            .Descendants(Main + "c").Select(c => c.Attribute("r")!.Value);
 
        Assert.Equal(new[] { "A1", "A2" }, refs);
    }
 
    [Fact]
    public void AddRow_NullValue_SkipsCellInOutput()
    {
        var bytes = new ExcelWorkbookBuilder()
            .AddSheet("Sheet1", s => s.AddRow("a", null, "c"))
            .Build();
 
        var refs = LoadEntry(bytes, "xl/worksheets/sheet1.xml")
            .Descendants(Main + "c").Select(c => c.Attribute("r")!.Value);
 
        Assert.Equal(new[] { "A1", "C1" }, refs);
    }
 
    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void SetCell_NonFiniteNumber_ThrowsArgumentOutOfRangeException(double value)
    {
        var builder = new ExcelWorkbookBuilder();
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            builder.AddSheet("Sheet1", s => s.SetCell(1, 1, value)));
    }
 
    [Fact]
    public void AddSheet_DuplicateName_ThrowsArgumentException()
    {
        var builder = new ExcelWorkbookBuilder().AddSheet("Sheet1", _ => { });
        Assert.Throws<ArgumentException>(() => builder.AddSheet("sheet1", _ => { }));
    }
 
    [Fact]
    public void AddSheet_InvalidName_ThrowsArgumentException()
    {
        var builder = new ExcelWorkbookBuilder();
        Assert.Throws<ArgumentException>(() => builder.AddSheet("bad:name", _ => { }));
    }
 
    [Fact]
    public void Build_NoSheets_ThrowsInvalidOperationException()
        => Assert.Throws<InvalidOperationException>(() => new ExcelWorkbookBuilder().Build());
 
    [Theory]
    [InlineData("1900-01-01", "1")]        // Excel's serial 1
    [InlineData("1900-02-28", "59")]       // last day before Excel's phantom 1900-02-29
    [InlineData("1900-03-01", "61")]       // first day the OLE and Excel serials agree again
    [InlineData("2026-01-01", "46023")]
    [InlineData("2026-01-01T12:00:00", "46023.5")]
    public void SetCell_DateTimeValue_WritesExcelSerialNumber(string date, string expectedSerial)
    {
        var bytes = new ExcelWorkbookBuilder()
            .AddSheet("Sheet1", s => s.SetCell(1, 1, DateTime.Parse(date, System.Globalization.CultureInfo.InvariantCulture)))
            .Build();
 
        var cell = LoadEntry(bytes, "xl/worksheets/sheet1.xml").Descendants(Main + "c").Single();
        Assert.Null(cell.Attribute("t")); // a date is a plain number cell - the format makes it a date
        Assert.Equal(expectedSerial, cell.Element(Main + "v")!.Value);
    }
 
    [Fact]
    public void SetCell_DateTimeValue_GetsDefaultDateNumberFormat()
    {
        var bytes = new ExcelWorkbookBuilder()
            .AddSheet("Sheet1", s => s.SetCell(1, 1, new DateTime(2026, 1, 1)))
            .Build();
 
        var cell = LoadEntry(bytes, "xl/worksheets/sheet1.xml").Descendants(Main + "c").Single();
        var styleIndex = int.Parse(cell.Attribute("s")!.Value);
 
        var styles = LoadEntry(bytes, "xl/styles.xml");
        var xf = styles.Descendants(Main + "cellXfs").Single().Elements(Main + "xf").ElementAt(styleIndex);
        var numFmtId = xf.Attribute("numFmtId")!.Value;
        var format = styles.Descendants(Main + "numFmt").Single(n => n.Attribute("numFmtId")!.Value == numFmtId);
        Assert.Equal("yyyy-mm-dd", format.Attribute("formatCode")!.Value);
    }
 
    [Fact]
    public void SetCell_DateTimeValue_ExplicitNumberFormatWinsOverDefault()
    {
        var bytes = new ExcelWorkbookBuilder()
            .AddSheet("Sheet1", s => s
                .SetCell(1, 1, new DateTime(2026, 1, 1))
                .SetStyle(1, 1, st => st.SetNumberFormat("dd/mm/yyyy")))
            .Build();
 
        var styles = LoadEntry(bytes, "xl/styles.xml");
        var formats = styles.Descendants(Main + "numFmt").Select(n => n.Attribute("formatCode")!.Value).ToList();
        Assert.Equal(new[] { "dd/mm/yyyy" }, formats); // the default yyyy-mm-dd was never registered
    }
 
    [Fact]
    public void SetCell_DateTimeBefore1900_ThrowsArgumentOutOfRangeException()
    {
        new ExcelWorkbookBuilder().AddSheet("Sheet1", s =>
            Assert.Throws<ArgumentOutOfRangeException>(() => s.SetCell(1, 1, new DateTime(1899, 12, 31))));
    }
 
    [Fact]
    public void AddRow_DateTimeAndDateTimeOffset_AreStoredAsDates()
    {
        var bytes = new ExcelWorkbookBuilder()
            .AddSheet("Sheet1", s => s.AddRow(new DateTime(2026, 1, 1), new DateTimeOffset(2026, 1, 2, 0, 0, 0, TimeSpan.FromHours(5))))
            .Build();
 
        var values = LoadEntry(bytes, "xl/worksheets/sheet1.xml").Descendants(Main + "v").Select(v => v.Value).ToList();
        Assert.Equal(new[] { "46023", "46024" }, values); // DateTimeOffset keeps its own wall-clock time
    }
 
    [Fact]
    public void Build_MultipleSheets_ContentTypesWorkbookAndRelsAgreeOnSheetCount()
    {
        var bytes = new ExcelWorkbookBuilder()
            .AddSheet("One", s => s.AddRow("a"))
            .AddSheet("Two", s => s.AddRow("b"))
            .AddSheet("Three", s => s.AddRow("c"))
            .Build();
 
        var contentTypesOverrides = LoadEntry(bytes, "[Content_Types].xml")
            .Descendants(XNamespace.Get("http://schemas.openxmlformats.org/package/2006/content-types") + "Override")
            .Count(o => o.Attribute("PartName")!.Value.StartsWith("/xl/worksheets/"));
        var workbookSheets = LoadEntry(bytes, "xl/workbook.xml").Descendants(Main + "sheet").ToList();
        var workbookRels = LoadEntry(bytes, "xl/_rels/workbook.xml.rels")
            .Descendants(XNamespace.Get("http://schemas.openxmlformats.org/package/2006/relationships") + "Relationship")
            .ToList();
 
        Assert.Equal(3, contentTypesOverrides);
        Assert.Equal(3, workbookSheets.Count);
        // Three worksheet relationships plus the styles part - each with its own rId, and every
        // <sheet r:id> must resolve to the worksheet relationship for that sheet (not to styles).
        Assert.Equal(4, workbookRels.Count);
        Assert.Equal(4, workbookRels.Select(r => r.Attribute("Id")!.Value).Distinct().Count());
        Assert.Single(workbookRels, r => r.Attribute("Target")!.Value == "styles.xml");
 
        var relsById = workbookRels.ToDictionary(r => r.Attribute("Id")!.Value, r => r.Attribute("Target")!.Value);
        var rNs = XNamespace.Get("http://schemas.openxmlformats.org/officeDocument/2006/relationships");
        Assert.Equal(
            new[] { "worksheets/sheet1.xml", "worksheets/sheet2.xml", "worksheets/sheet3.xml" },
            workbookSheets.Select(s => relsById[s.Attribute(rNs + "id")!.Value]));
        Assert.Equal(new[] { "One", "Two", "Three" }, workbookSheets.Select(s => s.Attribute("name")!.Value));
 
        using var archive = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        Assert.NotNull(archive.GetEntry("xl/worksheets/sheet1.xml"));
        Assert.NotNull(archive.GetEntry("xl/worksheets/sheet2.xml"));
        Assert.NotNull(archive.GetEntry("xl/worksheets/sheet3.xml"));
    }
 
    [Fact]
    public void Save_ToFilePath_WritesReadableZipFile()
    {
        var tempPath = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid()}.xlsx");
        try
        {
            new ExcelWorkbookBuilder().AddSheet("Sheet1", s => s.AddRow("a")).Save(tempPath);
 
            using var archive = ZipFile.OpenRead(tempPath);
            Assert.NotNull(archive.GetEntry("xl/workbook.xml"));
        }
        finally
        {
            File.Delete(tempPath);
        }
    }
 
    [Fact]
    public async Task SaveAsync_ToStream_DoesNotCloseStream()
    {
        using var stream = new MemoryStream();
        await new ExcelWorkbookBuilder().AddSheet("Sheet1", s => s.AddRow("a")).SaveAsync(stream);
 
        Assert.True(stream.CanRead);
        Assert.True(stream.Length > 0);
    }
 
    [Fact]
    public void AddImage_Png_EmbedsMediaAndWiresDrawingRelationshipAndContentType()
    {
        var png = TestImages.CreatePng(10, 5, withAlpha: false);
        var bytes = new ExcelWorkbookBuilder()
            .AddSheet("Sheet1", s => s.AddImage(png, row: 2, column: 3))
            .Build();
 
        using var archive = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        var mediaEntry = archive.GetEntry("xl/media/image1.png");
        Assert.NotNull(mediaEntry);
        using (var mediaStream = mediaEntry!.Open())
        using (var mediaBytes = new MemoryStream())
        {
            mediaStream.CopyTo(mediaBytes);
            Assert.Equal(png, mediaBytes.ToArray());
        }
 
        var sheet = LoadEntry(bytes, "xl/worksheets/sheet1.xml");
        var drawingRef = sheet.Descendants(Main + "drawing").Single();
        Assert.Equal("rId1", drawingRef.Attribute(XNamespace.Get("http://schemas.openxmlformats.org/officeDocument/2006/relationships") + "id")!.Value);
 
        var sheetRels = LoadEntry(bytes, "xl/worksheets/_rels/sheet1.xml.rels");
        var rel = XNamespace.Get("http://schemas.openxmlformats.org/package/2006/relationships");
        var sheetToDrawing = sheetRels.Descendants(rel + "Relationship").Single();
        Assert.Equal("../drawings/drawing1.xml", sheetToDrawing.Attribute("Target")!.Value);
 
        var drawing = LoadEntry(bytes, "xl/drawings/drawing1.xml");
        var xdr = XNamespace.Get("http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing");
        var from = drawing.Descendants(xdr + "from").Single();
        Assert.Equal("2", from.Element(xdr + "col")!.Value); // 0-based: column 3 -> 2
        Assert.Equal("1", from.Element(xdr + "row")!.Value); // 0-based: row 2 -> 1
 
        var drawingRels = LoadEntry(bytes, "xl/drawings/_rels/drawing1.xml.rels");
        var drawingToMedia = drawingRels.Descendants(rel + "Relationship").Single();
        Assert.Equal("../media/image1.png", drawingToMedia.Attribute("Target")!.Value);
 
        var contentTypes = LoadEntry(bytes, "[Content_Types].xml");
        var ct = XNamespace.Get("http://schemas.openxmlformats.org/package/2006/content-types");
        Assert.Contains(contentTypes.Descendants(ct + "Override"),
            o => o.Attribute("PartName")!.Value == "/xl/drawings/drawing1.xml");
    }
 
    [Fact]
    public void AddImage_NoWidthOrHeightGiven_DefaultsSizeFromPixelDimensionsAt96Dpi()
    {
        var png = TestImages.CreatePng(96, 192, withAlpha: false);
        var bytes = new ExcelWorkbookBuilder()
            .AddSheet("Sheet1", s => s.AddImage(png, row: 1, column: 1))
            .Build();
 
        var drawing = LoadEntry(bytes, "xl/drawings/drawing1.xml");
        var xdr = XNamespace.Get("http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing");
        var ext = drawing.Descendants(xdr + "ext").First();
 
        Assert.Equal("914400", ext.Attribute("cx")!.Value);
        Assert.Equal("1828800", ext.Attribute("cy")!.Value);
    }
 
    [Fact]
    public void AddImage_TwoDifferentImagesOnSameSheet_BothAnchorsReferenceDistinctCorrectMedia()
    {
        var imageA = TestImages.CreatePng(4, 4, withAlpha: false);
        var imageB = TestImages.CreatePng(8, 8, withAlpha: false);
 
        var bytes = new ExcelWorkbookBuilder()
            .AddSheet("Sheet1", s => s
                .AddImage(imageA, row: 1, column: 1)
                .AddImage(imageB, row: 10, column: 10))
            .Build();
 
        using var archive = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        Assert.NotNull(archive.GetEntry("xl/media/image1.png"));
        Assert.NotNull(archive.GetEntry("xl/media/image2.png"));
 
        var drawing = LoadEntry(bytes, "xl/drawings/drawing1.xml");
        var xdr = XNamespace.Get("http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing");
        var a = XNamespace.Get("http://schemas.openxmlformats.org/drawingml/2006/main");
        var r = XNamespace.Get("http://schemas.openxmlformats.org/officeDocument/2006/relationships");
        var anchors = drawing.Descendants(xdr + "oneCellAnchor").ToList();
        Assert.Equal(2, anchors.Count);
 
        var firstAnchorRId = anchors[0].Descendants(a + "blip").Single().Attribute(r + "embed")!.Value;
        var secondAnchorRId = anchors[1].Descendants(a + "blip").Single().Attribute(r + "embed")!.Value;
        Assert.NotEqual(firstAnchorRId, secondAnchorRId);
 
        var drawingRels = LoadEntry(bytes, "xl/drawings/_rels/drawing1.xml.rels");
        var rel = XNamespace.Get("http://schemas.openxmlformats.org/package/2006/relationships");
        var relsById = drawingRels.Descendants(rel + "Relationship")
            .ToDictionary(e => e.Attribute("Id")!.Value, e => e.Attribute("Target")!.Value);
 
        // First anchor (imageA, 4x4) must point at image1.png; second (imageB, 8x8) at image2.png -
        // not swapped, and each anchor's own extent must match its own image's natural size.
        Assert.Equal("../media/image1.png", relsById[firstAnchorRId]);
        Assert.Equal("../media/image2.png", relsById[secondAnchorRId]);
 
        var firstExt = anchors[0].Element(xdr + "ext")!;
        var secondExt = anchors[1].Element(xdr + "ext")!;
        Assert.NotEqual(firstExt.Attribute("cx")!.Value, secondExt.Attribute("cx")!.Value);
    }
 
    [Fact]
    public void AddImage_SheetWithoutImages_OmitsDrawingPartsEntirely()
    {
        var bytes = new ExcelWorkbookBuilder()
            .AddSheet("Sheet1", s => s.SetCell(1, 1, "Hello"))
            .Build();
 
        using var archive = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        Assert.Null(archive.GetEntry("xl/worksheets/_rels/sheet1.xml.rels"));
        Assert.Null(archive.GetEntry("xl/drawings/drawing1.xml"));
    }
 
    [Fact]
    public void AddImage_SameBytesOnTwoSheets_EmbedsOnlyOneMediaPart()
    {
        var png = TestImages.CreatePng(4, 4, withAlpha: false);
        var bytes = new ExcelWorkbookBuilder()
            .AddSheet("Sheet1", s => s.AddImage(png, 1, 1))
            .AddSheet("Sheet2", s => s.AddImage(png, 1, 1))
            .Build();
 
        using var archive = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        Assert.NotNull(archive.GetEntry("xl/media/image1.png"));
        Assert.Null(archive.GetEntry("xl/media/image2.png"));
        Assert.NotNull(archive.GetEntry("xl/drawings/drawing1.xml"));
        Assert.NotNull(archive.GetEntry("xl/drawings/drawing2.xml"));
    }
 
    [Fact]
    public void AddImage_OnlySecondSheetHasImage_DrawingIsNumberedBySheetPositionNotSequentially()
    {
        // Sheet1 has no image; only Sheet2 does. The drawing part must be "drawing2.xml" (matching
        // Sheet2's actual position), not "drawing1.xml" from treating drawings as sequential
        // regardless of which sheet they belong to.
        var png = TestImages.CreatePng(4, 4, withAlpha: false);
        var bytes = new ExcelWorkbookBuilder()
            .AddSheet("Sheet1", s => s.SetCell(1, 1, "no image here"))
            .AddSheet("Sheet2", s => s.AddImage(png, 1, 1))
            .Build();
 
        using var archive = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        Assert.Null(archive.GetEntry("xl/worksheets/_rels/sheet1.xml.rels"));
        Assert.Null(archive.GetEntry("xl/drawings/drawing1.xml"));
        Assert.NotNull(archive.GetEntry("xl/worksheets/_rels/sheet2.xml.rels"));
        Assert.NotNull(archive.GetEntry("xl/drawings/drawing2.xml"));
 
        var contentTypes = LoadEntry(bytes, "[Content_Types].xml");
        var ct = XNamespace.Get("http://schemas.openxmlformats.org/package/2006/content-types");
        Assert.Contains(contentTypes.Descendants(ct + "Override"),
            o => o.Attribute("PartName")!.Value == "/xl/drawings/drawing2.xml");
        Assert.DoesNotContain(contentTypes.Descendants(ct + "Override"),
            o => o.Attribute("PartName")!.Value == "/xl/drawings/drawing1.xml");
    }
 
    [Fact]
    public void AddImage_RowOrColumnOutOfRange_ThrowsArgumentOutOfRangeException()
    {
        var png = TestImages.CreatePng(4, 4, withAlpha: false);
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new ExcelWorkbookBuilder().AddSheet("Sheet1", s => s.AddImage(png, row: 0, column: 1)));
    }
 
    [Fact]
    public void AddImage_UnrecognizedBytes_ThrowsNotSupportedException()
    {
        Assert.Throws<NotSupportedException>(() =>
            new ExcelWorkbookBuilder().AddSheet("Sheet1", s => s.AddImage(new byte[] { 1, 2, 3 }, 1, 1)));
    }
 
    [Fact]
    public void AddImage_CallerMutatesArrayAfterAdding_BuildIsUnaffected()
    {
        var png = TestImages.CreatePng(4, 4, withAlpha: false);
        var builder = new ExcelWorkbookBuilder().AddSheet("Sheet1", s => s.AddImage(png, 1, 1));
 
        for (var i = 0; i < png.Length; i++)
            png[i] = 0;
 
        var bytes = builder.Build();
        using var archive = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        using var mediaStream = archive.GetEntry("xl/media/image1.png")!.Open();
        using var mediaBytes = new MemoryStream();
        mediaStream.CopyTo(mediaBytes);
 
        var expectedPng = TestImages.CreatePng(4, 4, withAlpha: false);
        Assert.Equal(expectedPng, mediaBytes.ToArray());
    }
 
    private static XDocument LoadEntry(byte[] workbookBytes, string entryName)
    {
        using var archive = new ZipArchive(new MemoryStream(workbookBytes), ZipArchiveMode.Read);
        using var stream = archive.GetEntry(entryName)!.Open();
        return XDocument.Load(stream);
    }
}
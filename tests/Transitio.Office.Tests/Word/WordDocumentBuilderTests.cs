using System.IO.Compression;
using System.Xml.Linq;
 
namespace Transitio.Office.Tests;
 
public class WordDocumentBuilderTests
{
    private static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
 
    [Fact]
    public void Build_EmptyDocument_ProducesRequiredPackageParts()
    {
        var bytes = new WordDocumentBuilder().Build();
 
        using var archive = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        Assert.NotNull(archive.GetEntry("[Content_Types].xml"));
        Assert.NotNull(archive.GetEntry("_rels/.rels"));
        Assert.NotNull(archive.GetEntry("word/document.xml"));
        Assert.NotNull(archive.GetEntry("docProps/core.xml"));
        Assert.NotNull(archive.GetEntry("docProps/app.xml"));
    }
 
    [Fact]
    public void Build_ContentTypes_DeclaresDocumentMainOverride()
    {
        var bytes = new WordDocumentBuilder().Build();
        var contentTypes = LoadEntry(bytes, "[Content_Types].xml");
        var ct = XNamespace.Get("http://schemas.openxmlformats.org/package/2006/content-types");
 
        var hasOverride = contentTypes.Descendants(ct + "Override")
            .Any(o => o.Attribute("PartName")!.Value == "/word/document.xml");
        Assert.True(hasOverride);
    }
 
    [Fact]
    public void Build_PackageRels_PointsToDocumentXml()
    {
        var bytes = new WordDocumentBuilder().Build();
        var rels = LoadEntry(bytes, "_rels/.rels");
        var rel = XNamespace.Get("http://schemas.openxmlformats.org/package/2006/relationships");
 
        var hasDocumentRel = rels.Descendants(rel + "Relationship")
            .Any(r => r.Attribute("Target")!.Value == "word/document.xml");
        Assert.True(hasDocumentRel);
    }
 
    [Fact]
    public void AddParagraph_PlainText_AppearsAsSingleRunInDocumentXml()
    {
        var bytes = new WordDocumentBuilder().AddParagraph("Hello").Build();
        var document = LoadEntry(bytes, "word/document.xml");
 
        Assert.Equal("Hello", document.Descendants(W + "t").Single().Value);
    }
 
    [Fact]
    public void AddParagraph_WithBoldConfigure_EmitsBoldRunProperty()
    {
        var bytes = new WordDocumentBuilder().AddParagraph("Hello", o => o.SetBold()).Build();
        var document = LoadEntry(bytes, "word/document.xml");
 
        var rPr = document.Descendants(W + "rPr").Single();
        Assert.NotNull(rPr.Element(W + "b"));
    }
 
    [Fact]
    public void AddParagraph_RunWithUnderlineAndSize_EmitsSchemaOrderedRunProperties()
    {
        // CT_RPr requires sz/szCs before u in document order - Word (and strict validators)
        // reject or silently reorder an out-of-sequence rPr.
        var bytes = new WordDocumentBuilder()
            .AddParagraph("Hello", o => o.SetUnderline().SetFontSize(14))
            .Build();
        var document = LoadEntry(bytes, "word/document.xml");
 
        var rPr = document.Descendants(W + "rPr").Single();
        var childNames = rPr.Elements().Select(e => e.Name.LocalName).ToList();
 
        Assert.Equal(new[] { "sz", "szCs", "u" }, childNames);
    }
 
    [Fact]
    public void AddParagraph_JustifiedWithSpacing_EmitsSchemaOrderedParagraphProperties()
    {
        // CT_PPr requires spacing before jc in document order.
        var bytes = new WordDocumentBuilder()
            .AddParagraph("Hello", o => o
                .SetAlignment(WordParagraphAlignment.Justify)
                .SetSpacingBefore(10)
                .SetSpacingAfter(10))
            .Build();
        var document = LoadEntry(bytes, "word/document.xml");
 
        var pPr = document.Descendants(W + "pPr").Single();
        var childNames = pPr.Elements().Select(e => e.Name.LocalName).ToList();
 
        Assert.Equal(new[] { "spacing", "jc" }, childNames);
    }
 
    [Theory]
    [InlineData("#FF0000", "FF0000")]
    [InlineData("FF0000", "FF0000")]
    [InlineData("#abcdef", "abcdef")]
    public void AddParagraph_WithFontColor_StripsLeadingHashIfPresent(string input, string expected)
    {
        var bytes = new WordDocumentBuilder().AddParagraph("Hello", o => o.SetFontColor(input)).Build();
        var document = LoadEntry(bytes, "word/document.xml");
 
        var color = document.Descendants(W + "color").Single();
        Assert.Equal(expected, color.Attribute(W + "val")!.Value);
    }
 
    [Theory]
    [InlineData("red")]
    [InlineData("FF00")]
    [InlineData("GGGGGG")]
    public void AddParagraph_WithInvalidFontColor_ThrowsArgumentException(string invalidColor)
    {
        var builder = new WordDocumentBuilder();
        Assert.Throws<ArgumentException>(() => builder.AddParagraph("Hello", o => o.SetFontColor(invalidColor)));
    }
 
    [Fact]
    public void AddParagraph_WithFontSize_EmitsHalfPointSizeValue()
    {
        var bytes = new WordDocumentBuilder().AddParagraph("Hello", o => o.SetFontSize(24)).Build();
        var document = LoadEntry(bytes, "word/document.xml");
 
        var sz = document.Descendants(W + "sz").Single();
        Assert.Equal("48", sz.Attribute(W + "val")!.Value);
    }
 
    [Fact]
    public void AddParagraph_WithAlignmentJustify_EmitsJcBoth()
    {
        var bytes = new WordDocumentBuilder()
            .AddParagraph("Hello", o => o.SetAlignment(WordParagraphAlignment.Justify))
            .Build();
        var document = LoadEntry(bytes, "word/document.xml");
 
        var jc = document.Descendants(W + "jc").Single();
        Assert.Equal("both", jc.Attribute(W + "val")!.Value);
    }
 
    [Fact]
    public void AddParagraph_ActionOverload_AllowsMixedFormattingRunsInSameParagraph()
    {
        var bytes = new WordDocumentBuilder()
            .AddParagraph(p => p.AddRun("Bold", r => r.SetBold()).AddRun(" plain"))
            .Build();
        var document = LoadEntry(bytes, "word/document.xml");
 
        var paragraph = document.Descendants(W + "p").Single();
        var runs = paragraph.Elements(W + "r").ToList();
 
        Assert.Equal(2, runs.Count);
        Assert.NotNull(runs[0].Element(W + "rPr")?.Element(W + "b"));
        Assert.Null(runs[1].Element(W + "rPr"));
    }
 
    [Fact]
    public void AddTable_WithRows_EmitsCorrectRowAndCellCount()
    {
        var bytes = new WordDocumentBuilder()
            .AddTable(2, t => t.AddRow("A1", "B1").AddRow("A2", "B2"))
            .Build();
        var document = LoadEntry(bytes, "word/document.xml");
 
        var rows = document.Descendants(W + "tbl").Single().Elements(W + "tr").ToList();
        Assert.Equal(2, rows.Count);
        Assert.Equal(2, rows[0].Elements(W + "tc").Count());
        Assert.Equal("A1", rows[0].Elements(W + "tc").First().Descendants(W + "t").Single().Value);
    }
 
    [Fact]
    public void AddTable_WithoutSetColumnWidths_StillEmitsRequiredTblGrid()
    {
        // w:tblGrid is a required child of CT_Tbl, not optional - a table built without ever
        // calling SetColumnWidths must still get one (with an evenly-distributed fallback).
        var bytes = new WordDocumentBuilder()
            .AddTable(3, t => t.AddRow("A", "B", "C"))
            .Build();
        var document = LoadEntry(bytes, "word/document.xml");
 
        var grid = document.Descendants(W + "tblGrid").Single();
        Assert.Equal(3, grid.Elements(W + "gridCol").Count());
 
        var firstCell = document.Descendants(W + "tc").First();
        Assert.NotNull(firstCell.Element(W + "tcPr")?.Element(W + "tcW"));
    }
 
    [Fact]
    public void AddTable_CellTextCountMismatch_ThrowsArgumentException()
    {
        var builder = new WordDocumentBuilder();
        Assert.Throws<ArgumentException>(() => builder.AddTable(3, t => t.AddRow("a", "b")));
    }
 
    [Fact]
    public void SetPageSize_A4_EmitsExpectedPgSzDimensions()
    {
        var bytes = new WordDocumentBuilder().SetPageSize(WordPageSize.A4).Build();
        var document = LoadEntry(bytes, "word/document.xml");
 
        var pgSz = document.Descendants(W + "pgSz").Single();
        Assert.Equal("11906", pgSz.Attribute(W + "w")!.Value);
        Assert.Equal("16838", pgSz.Attribute(W + "h")!.Value);
    }
 
    [Fact]
    public void Save_ToFilePath_WritesReadableZipFile()
    {
        var tempPath = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid()}.docx");
        try
        {
            new WordDocumentBuilder().AddParagraph("Hello").Save(tempPath);
 
            using var archive = ZipFile.OpenRead(tempPath);
            Assert.NotNull(archive.GetEntry("word/document.xml"));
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
        await new WordDocumentBuilder().AddParagraph("Hello").SaveAsync(stream);
 
        Assert.True(stream.CanRead);
        Assert.True(stream.Length > 0);
    }
 
    [Fact]
    public void AddParagraph_NullText_ThrowsArgumentNullException()
    {
        var builder = new WordDocumentBuilder();
        Assert.Throws<ArgumentNullException>(() => builder.AddParagraph((string)null!));
    }
 
    [Fact]
    public void AddImage_Png_EmbedsMediaPartAndWiresRelationshipAndContentType()
    {
        var png = TestImages.CreatePng(10, 5, withAlpha: false);
        var bytes = new WordDocumentBuilder().AddImage(png).Build();
 
        using var archive = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        var mediaEntry = archive.GetEntry("word/media/image1.png");
        Assert.NotNull(mediaEntry);
 
        using (var mediaStream = mediaEntry!.Open())
        using (var mediaBytes = new MemoryStream())
        {
            mediaStream.CopyTo(mediaBytes);
            Assert.Equal(png, mediaBytes.ToArray());
        }
 
        var rel = XNamespace.Get("http://schemas.openxmlformats.org/package/2006/relationships");
        var rels = LoadEntry(bytes, "word/_rels/document.xml.rels");
        var relationship = rels.Descendants(rel + "Relationship").Single();
        Assert.Equal("media/image1.png", relationship.Attribute("Target")!.Value);
        var relId = relationship.Attribute("Id")!.Value;
 
        var ct = XNamespace.Get("http://schemas.openxmlformats.org/package/2006/content-types");
        var contentTypes = LoadEntry(bytes, "[Content_Types].xml");
        Assert.Contains(contentTypes.Descendants(ct + "Default"),
            d => d.Attribute("Extension")!.Value == "png" && d.Attribute("ContentType")!.Value == "image/png");
 
        var document = LoadEntry(bytes, "word/document.xml");
        var r = XNamespace.Get("http://schemas.openxmlformats.org/officeDocument/2006/relationships");
        var blip = document.Descendants(XNamespace.Get("http://schemas.openxmlformats.org/drawingml/2006/main") + "blip").Single();
        Assert.Equal(relId, blip.Attribute(r + "embed")!.Value);
    }
 
    [Fact]
    public void AddImage_NoWidthOrHeightGiven_DefaultsSizeFromPixelDimensionsAt96Dpi()
    {
        var png = TestImages.CreatePng(96, 192, withAlpha: false); // 1in x 2in at 96 DPI
        var bytes = new WordDocumentBuilder().AddImage(png).Build();
 
        var document = LoadEntry(bytes, "word/document.xml");
        var wp = XNamespace.Get("http://schemas.openxmlformats.org/drawingml/2006/wordprocessingDrawing");
        var extent = document.Descendants(wp + "extent").Single();
 
        // 1 point = 12700 EMU; 96px/96dpi = 1in = 72pt = 914400 EMU, 192px = 2in = 1828800 EMU.
        Assert.Equal("914400", extent.Attribute("cx")!.Value);
        Assert.Equal("1828800", extent.Attribute("cy")!.Value);
    }
 
    [Fact]
    public void AddImage_ExplicitSize_OverridesNaturalPixelSize()
    {
        var png = TestImages.CreatePng(96, 96, withAlpha: false);
        var bytes = new WordDocumentBuilder().AddImage(png, widthPoints: 50, heightPoints: 25).Build();
 
        var document = LoadEntry(bytes, "word/document.xml");
        var wp = XNamespace.Get("http://schemas.openxmlformats.org/drawingml/2006/wordprocessingDrawing");
        var extent = document.Descendants(wp + "extent").Single();
 
        Assert.Equal((50 * 12700).ToString(), extent.Attribute("cx")!.Value);
        Assert.Equal((25 * 12700).ToString(), extent.Attribute("cy")!.Value);
    }
 
    [Fact]
    public void AddImage_SameBytesAddedTwice_EmbedsOnlyOneMediaPartButTwoDrawings()
    {
        var png = TestImages.CreatePng(4, 4, withAlpha: false);
        var bytes = new WordDocumentBuilder().AddImage(png).AddImage(png).Build();
 
        using var archive = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        Assert.NotNull(archive.GetEntry("word/media/image1.png"));
        Assert.Null(archive.GetEntry("word/media/image2.png"));
 
        var document = LoadEntry(bytes, "word/document.xml");
        var pic = XNamespace.Get("http://schemas.openxmlformats.org/drawingml/2006/picture");
        Assert.Equal(2, document.Descendants(pic + "pic").Count());
    }
 
    [Fact]
    public void AddImage_TwoDifferentImages_BothEmbeddedWithDistinctCorrectRelationships()
    {
        var imageA = TestImages.CreatePng(4, 4, withAlpha: false);
        var imageB = TestImages.CreatePng(8, 8, withAlpha: false);
 
        var bytes = new WordDocumentBuilder().AddImage(imageA).AddImage(imageB).Build();
 
        using var archive = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        var media1 = archive.GetEntry("word/media/image1.png")!;
        var media2 = archive.GetEntry("word/media/image2.png")!;
 
        using (var s1 = media1.Open())
        using (var b1 = new MemoryStream())
        {
            s1.CopyTo(b1);
            Assert.Equal(imageA, b1.ToArray());
        }
        using (var s2 = media2.Open())
        using (var b2 = new MemoryStream())
        {
            s2.CopyTo(b2);
            Assert.Equal(imageB, b2.ToArray());
        }
 
        var document = LoadEntry(bytes, "word/document.xml");
        var blips = document.Descendants(XNamespace.Get("http://schemas.openxmlformats.org/drawingml/2006/main") + "blip").ToList();
        var r = XNamespace.Get("http://schemas.openxmlformats.org/officeDocument/2006/relationships");
        Assert.Equal(2, blips.Count);
        var firstRId = blips[0].Attribute(r + "embed")!.Value;
        var secondRId = blips[1].Attribute(r + "embed")!.Value;
        Assert.NotEqual(firstRId, secondRId);
 
        var rels = LoadEntry(bytes, "word/_rels/document.xml.rels");
        var rel = XNamespace.Get("http://schemas.openxmlformats.org/package/2006/relationships");
        var relsById = rels.Descendants(rel + "Relationship")
            .ToDictionary(e => e.Attribute("Id")!.Value, e => e.Attribute("Target")!.Value);
 
        Assert.Equal("media/image1.png", relsById[firstRId]);
        Assert.Equal("media/image2.png", relsById[secondRId]);
    }
 
    [Fact]
    public void AddImage_NoImagesInDocument_OmitsDocumentRelationshipsPart()
    {
        var bytes = new WordDocumentBuilder().AddParagraph("Hello").Build();
 
        using var archive = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        Assert.Null(archive.GetEntry("word/_rels/document.xml.rels"));
    }
 
    [Fact]
    public void AddImage_UnrecognizedBytes_ThrowsNotSupportedException()
    {
        var builder = new WordDocumentBuilder();
        Assert.Throws<NotSupportedException>(() => builder.AddImage(new byte[] { 1, 2, 3 }));
    }
 
    [Fact]
    public void AddImage_CallerMutatesArrayAfterAdding_BuildIsUnaffected()
    {
        var png = TestImages.CreatePng(4, 4, withAlpha: false);
        var builder = new WordDocumentBuilder().AddImage(png);
 
        for (var i = 0; i < png.Length; i++)
            png[i] = 0;
 
        var bytes = builder.Build();
        using var archive = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        using var mediaStream = archive.GetEntry("word/media/image1.png")!.Open();
        using var mediaBytes = new MemoryStream();
        mediaStream.CopyTo(mediaBytes);
 
        var expectedPng = TestImages.CreatePng(4, 4, withAlpha: false);
        Assert.Equal(expectedPng, mediaBytes.ToArray());
    }
 
    private static XDocument LoadEntry(byte[] documentBytes, string entryName)
    {
        using var archive = new ZipArchive(new MemoryStream(documentBytes), ZipArchiveMode.Read);
        using var stream = archive.GetEntry(entryName)!.Open();
        return XDocument.Load(stream);
    }
}
using System.IO.Compression;
using System.Xml.Linq;
 
namespace Transitio.Office.Tests;
 
public class WordStructureTests
{
    private static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    private static readonly XNamespace R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private static readonly XNamespace Rel = "http://schemas.openxmlformats.org/package/2006/relationships";
    private static readonly XNamespace Ct = "http://schemas.openxmlformats.org/package/2006/content-types";
 
    private const string HeaderType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/header";
    private const string FooterType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/footer";
    private const string NumberingType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/numbering";
    private const string HyperlinkType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/hyperlink";
 
    // --- headers and footers ----------------------------------------------------------------
 
    [Fact]
    public void SetHeader_WritesHeaderPartRelationshipContentTypeAndSectPrReference()
    {
        var bytes = new WordDocumentBuilder().SetHeader("Confidential").AddParagraph("Body").Build();
 
        var header = Load(bytes, "word/header1.xml");
        Assert.Equal(W + "hdr", header.Root!.Name);
        Assert.Equal("Confidential", header.Descendants(W + "t").Single().Value);
 
        var relationship = Relationships(bytes).Single(r => r.Attribute("Type")!.Value == HeaderType);
        Assert.Equal("header1.xml", relationship.Attribute("Target")!.Value);
 
        Assert.Contains(Load(bytes, "[Content_Types].xml").Descendants(Ct + "Override"),
            o => o.Attribute("PartName")!.Value == "/word/header1.xml"
              && o.Attribute("ContentType")!.Value == "application/vnd.openxmlformats-officedocument.wordprocessingml.header+xml");
 
        var reference = SectPr(bytes).Element(W + "headerReference")!;
        Assert.Equal("default", reference.Attribute(W + "type")!.Value);
        Assert.Equal(relationship.Attribute("Id")!.Value, reference.Attribute(R + "id")!.Value);
    }
 
    [Fact]
    public void SetFooter_WithPageNumbers_WritesFieldsInTheFooterPart()
    {
        var bytes = new WordDocumentBuilder()
            .SetFooter(f => f.AddRun("Page ").AddPageNumber().AddRun(" of ").AddPageCount())
            .AddParagraph("Body")
            .Build();
 
        var footer = Load(bytes, "word/footer1.xml");
        Assert.Equal(W + "ftr", footer.Root!.Name);
 
        var paragraph = footer.Descendants(W + "p").Single();
        Assert.Equal(new[] { "r", "fldSimple", "r", "fldSimple" }, paragraph.Elements().Select(e => e.Name.LocalName));
 
        var fields = paragraph.Elements(W + "fldSimple").ToList();
        Assert.Equal(" PAGE ", fields[0].Attribute(W + "instr")!.Value);
        Assert.Equal(" NUMPAGES ", fields[1].Attribute(W + "instr")!.Value);
        // A field carries a placeholder result until Word recalculates it on layout.
        Assert.Equal("1", fields[0].Descendants(W + "t").Single().Value);
    }
 
    [Fact]
    public void SetHeaderAndFooter_GetDistinctRelationshipIds_AndSectPrChildrenAreInSchemaOrder()
    {
        var bytes = new WordDocumentBuilder().SetHeader("H").SetFooter("F").AddParagraph("Body").Build();
 
        var sectPr = SectPr(bytes);
        Assert.Equal(new[] { "headerReference", "footerReference", "pgSz", "pgMar" }, sectPr.Elements().Select(e => e.Name.LocalName));
 
        var headerId = sectPr.Element(W + "headerReference")!.Attribute(R + "id")!.Value;
        var footerId = sectPr.Element(W + "footerReference")!.Attribute(R + "id")!.Value;
        Assert.NotEqual(headerId, footerId);
 
        var byId = Relationships(bytes).ToDictionary(r => r.Attribute("Id")!.Value, r => r.Attribute("Type")!.Value);
        Assert.Equal(HeaderType, byId[headerId]);
        Assert.Equal(FooterType, byId[footerId]);
    }
 
    [Fact]
    public void SetHeader_WithFormatting_AppliesItToTheRun()
    {
        var bytes = new WordDocumentBuilder()
            .SetHeader("Title", o => o.SetBold().SetAlignment(WordParagraphAlignment.Center))
            .Build();
 
        var paragraph = Load(bytes, "word/header1.xml").Descendants(W + "p").Single();
        Assert.NotNull(paragraph.Descendants(W + "b").SingleOrDefault());
        Assert.Equal("center", paragraph.Element(W + "pPr")!.Element(W + "jc")!.Attribute(W + "val")!.Value);
    }
 
    [Fact]
    public void SetHeader_CalledTwice_KeepsOnlyTheLastOne()
    {
        var bytes = new WordDocumentBuilder().SetHeader("first").SetHeader("second").Build();
 
        Assert.Equal("second", Load(bytes, "word/header1.xml").Descendants(W + "t").Single().Value);
        Assert.Single(Relationships(bytes), r => r.Attribute("Type")!.Value == HeaderType);
    }
 
    [Fact]
    public void HeaderOrFooterWithAHyperlink_IsRejected_BecauseTheirRelationshipsAreNotWritten()
    {
        Assert.Throws<NotSupportedException>(() =>
            new WordDocumentBuilder().SetHeader(h => h.AddHyperlink("x", "https://example.com")));
        Assert.Throws<NotSupportedException>(() =>
            new WordDocumentBuilder().SetFooter(f => f.AddHyperlink("x", "https://example.com")));
    }
 
    [Fact]
    public void SetHeaderAndFooter_NullArguments_Throw()
    {
        var builder = new WordDocumentBuilder();
        Assert.Throws<ArgumentNullException>(() => builder.SetHeader((string)null!));
        Assert.Throws<ArgumentNullException>(() => builder.SetHeader((Action<WordParagraphBuilder>)null!));
        Assert.Throws<ArgumentNullException>(() => builder.SetFooter((string)null!));
        Assert.Throws<ArgumentNullException>(() => builder.SetFooter((Action<WordParagraphBuilder>)null!));
    }
 
    [Fact]
    public void Document_WithoutAnyNewFeature_HasNoExtraPartsRelationshipsOrReferences()
    {
        var bytes = new WordDocumentBuilder().AddParagraph("plain").Build();
 
        using var archive = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        Assert.Null(archive.GetEntry("word/_rels/document.xml.rels"));
        Assert.Null(archive.GetEntry("word/header1.xml"));
        Assert.Null(archive.GetEntry("word/footer1.xml"));
        Assert.Null(archive.GetEntry("word/numbering.xml"));
        Assert.Equal(new[] { "pgSz", "pgMar" }, SectPr(bytes).Elements().Select(e => e.Name.LocalName));
 
        var overrides = Load(bytes, "[Content_Types].xml").Descendants(Ct + "Override").Select(o => o.Attribute("PartName")!.Value);
        Assert.DoesNotContain("/word/header1.xml", overrides);
        Assert.DoesNotContain("/word/numbering.xml", overrides);
    }
 
    // --- lists ------------------------------------------------------------------------------
 
    [Fact]
    public void AddBulletedList_WritesOneListParagraphPerItem_WithNumberingPartWired()
    {
        var bytes = new WordDocumentBuilder().AddBulletedList("one", "two", "three").Build();
 
        var paragraphs = Load(bytes, "word/document.xml").Descendants(W + "body").Single().Elements(W + "p").ToList();
        Assert.Equal(new[] { "one", "two", "three" }, paragraphs.Select(p => p.Descendants(W + "t").Single().Value));
 
        var numIds = paragraphs.Select(p => p.Element(W + "pPr")!.Element(W + "numPr")!.Element(W + "numId")!.Attribute(W + "val")!.Value).Distinct().ToList();
        Assert.Single(numIds); // every item belongs to the same list
        Assert.All(paragraphs, p => Assert.Equal("0", p.Element(W + "pPr")!.Element(W + "numPr")!.Element(W + "ilvl")!.Attribute(W + "val")!.Value));
 
        Assert.Single(Relationships(bytes), r => r.Attribute("Type")!.Value == NumberingType && r.Attribute("Target")!.Value == "numbering.xml");
        Assert.Contains(Load(bytes, "[Content_Types].xml").Descendants(Ct + "Override"),
            o => o.Attribute("PartName")!.Value == "/word/numbering.xml"
              && o.Attribute("ContentType")!.Value == "application/vnd.openxmlformats-officedocument.wordprocessingml.numbering+xml");
    }
 
    [Fact]
    public void AddNumberedList_EachListGetsItsOwnNumIdThatRestartsAtOne()
    {
        var bytes = new WordDocumentBuilder()
            .AddNumberedList("a", "b")
            .AddNumberedList("c", "d")
            .Build();
 
        var numIdsByItem = Load(bytes, "word/document.xml").Descendants(W + "p")
            .ToDictionary(
                p => p.Descendants(W + "t").Single().Value,
                p => p.Element(W + "pPr")!.Element(W + "numPr")!.Element(W + "numId")!.Attribute(W + "val")!.Value);
        Assert.Equal(numIdsByItem["a"], numIdsByItem["b"]);
        Assert.Equal(numIdsByItem["c"], numIdsByItem["d"]);
        Assert.NotEqual(numIdsByItem["a"], numIdsByItem["c"]);
 
        var nums = Load(bytes, "word/numbering.xml").Descendants(W + "num").ToList();
        Assert.Equal(2, nums.Count);
        Assert.All(nums, num =>
        {
            Assert.Equal("1", num.Element(W + "abstractNumId")!.Attribute(W + "val")!.Value);
            Assert.Equal("1", num.Element(W + "lvlOverride")!.Element(W + "startOverride")!.Attribute(W + "val")!.Value);
        });
    }
 
    [Fact]
    public void BulletedAndNumberedLists_PointAtTheirOwnAbstractDefinitions()
    {
        var bytes = new WordDocumentBuilder().AddBulletedList("b").AddNumberedList("n").Build();
 
        var numbering = Load(bytes, "word/numbering.xml");
        var formats = numbering.Descendants(W + "abstractNum")
            .ToDictionary(a => a.Attribute(W + "abstractNumId")!.Value, a => a.Element(W + "lvl")!.Element(W + "numFmt")!.Attribute(W + "val")!.Value);
        Assert.Equal("bullet", formats["0"]);
        Assert.Equal("decimal", formats["1"]);
 
        var nums = numbering.Descendants(W + "num").ToList();
        Assert.Equal("0", nums[0].Element(W + "abstractNumId")!.Attribute(W + "val")!.Value); // the bulleted list
        Assert.Equal("1", nums[1].Element(W + "abstractNumId")!.Attribute(W + "val")!.Value); // the numbered one
    }
 
    [Fact]
    public void Numbering_AbstractNumsPrecedeNums_AndEachLevelIsInSchemaOrder()
    {
        var bytes = new WordDocumentBuilder().AddBulletedList("x").AddNumberedList("y").Build();
 
        var root = Load(bytes, "word/numbering.xml").Root!;
        Assert.Equal(new[] { "abstractNum", "abstractNum", "num", "num" }, root.Elements().Select(e => e.Name.LocalName));
 
        foreach (var abstractNum in root.Elements(W + "abstractNum"))
        {
            Assert.Equal("multiLevelType", abstractNum.Elements().First().Name.LocalName);
            var levels = abstractNum.Elements(W + "lvl").ToList();
            Assert.Equal(9, levels.Count);
            Assert.All(levels, lvl => Assert.Equal(
                new[] { "start", "numFmt", "lvlText", "lvlJc", "pPr" }, lvl.Elements().Select(e => e.Name.LocalName)));
        }
    }
 
    [Fact]
    public void ListParagraphProperties_AreInSchemaOrder_NumPrThenSpacingThenJc()
    {
        // The public list API sets neither spacing nor alignment, so check the ordering directly
        // against the factory: numPr must precede spacing, which must precede jc.
        var run = new WordRun("x", false, false, false, null, null, null);
        var block = new WordParagraphBlock(new[] { run }, WordParagraphAlignment.Center, 6, 6, new WordListMembership(3, WordListKind.Bulleted));
 
        var pPr = WordMlElementFactory.BuildParagraph(block, relationships: null).Element(W + "pPr")!;
        Assert.Equal(new[] { "numPr", "spacing", "jc" }, pPr.Elements().Select(e => e.Name.LocalName));
        Assert.Equal(new[] { "ilvl", "numId" }, pPr.Element(W + "numPr")!.Elements().Select(e => e.Name.LocalName));
    }
 
    [Fact]
    public void AddList_EmptyOrNullArguments_Throw()
    {
        var builder = new WordDocumentBuilder();
        Assert.Throws<ArgumentException>(() => builder.AddBulletedList());
        Assert.Throws<ArgumentNullException>(() => builder.AddNumberedList(null!));
        Assert.Throws<ArgumentException>(() => builder.AddBulletedList("ok", null!));
    }
 
    [Fact]
    public void AddList_ItemsWithXmlSpecialCharacters_RoundTrip()
    {
        var bytes = new WordDocumentBuilder().AddBulletedList("R&D <draft> \"q\"").Build();
 
        Assert.Equal("R&D <draft> \"q\"", Load(bytes, "word/document.xml").Descendants(W + "t").Single().Value);
    }
 
    // --- hyperlinks -------------------------------------------------------------------------
 
    [Fact]
    public void AddHyperlink_WritesHyperlinkElementWithExternalRelationship()
    {
        var bytes = new WordDocumentBuilder()
            .AddParagraph(p => p.AddRun("See ").AddHyperlink("our site", "https://example.com/docs"))
            .Build();
 
        var paragraph = Load(bytes, "word/document.xml").Descendants(W + "p").Single();
        var hyperlink = paragraph.Element(W + "hyperlink")!;
        Assert.Equal("our site", hyperlink.Descendants(W + "t").Single().Value);
 
        var relationship = Relationships(bytes).Single(r => r.Attribute("Type")!.Value == HyperlinkType);
        Assert.Equal(relationship.Attribute("Id")!.Value, hyperlink.Attribute(R + "id")!.Value);
        Assert.Equal("https://example.com/docs", relationship.Attribute("Target")!.Value);
        Assert.Equal("External", relationship.Attribute("TargetMode")!.Value);
    }
 
    [Fact]
    public void AddHyperlink_DefaultsToBlueUnderline_ButCallerCanOverride()
    {
        var bytes = new WordDocumentBuilder()
            .AddParagraph(p => p
                .AddHyperlink("default", "https://example.com/a")
                .AddHyperlink("custom", "https://example.com/b", r => r.SetFontColor("#FF0000").SetBold()))
            .Build();
 
        var links = Load(bytes, "word/document.xml").Descendants(W + "hyperlink").ToList();
        Assert.Equal("0563C1", links[0].Descendants(W + "color").Single().Attribute(W + "val")!.Value);
        Assert.NotNull(links[0].Descendants(W + "u").SingleOrDefault());
        Assert.Equal("FF0000", links[1].Descendants(W + "color").Single().Attribute(W + "val")!.Value);
        Assert.NotNull(links[1].Descendants(W + "b").SingleOrDefault());
    }
 
    [Fact]
    public void AddHyperlink_SameUrlTwice_SharesOneRelationship_DifferentUrlsDoNot()
    {
        var bytes = new WordDocumentBuilder()
            .AddParagraph(p => p.AddHyperlink("a", "https://example.com/x").AddHyperlink("b", "https://example.com/x"))
            .AddParagraph(p => p.AddHyperlink("c", "https://example.com/y"))
            .Build();
 
        Assert.Equal(2, Relationships(bytes).Count(r => r.Attribute("Type")!.Value == HyperlinkType));
        var ids = Load(bytes, "word/document.xml").Descendants(W + "hyperlink").Select(h => h.Attribute(R + "id")!.Value).ToList();
        Assert.Equal(ids[0], ids[1]);
        Assert.NotEqual(ids[0], ids[2]);
    }
 
    [Fact]
    public void AddHyperlink_UrlWithAmpersand_RoundTripsThroughTheRelationshipsPart()
    {
        var bytes = new WordDocumentBuilder().AddParagraph(p => p.AddHyperlink("q", "https://example.com/?a=1&b=2")).Build();
 
        Assert.Equal("https://example.com/?a=1&b=2",
            Relationships(bytes).Single(r => r.Attribute("Type")!.Value == HyperlinkType).Attribute("Target")!.Value);
    }
 
    [Fact]
    public void AddHyperlink_MailtoIsAllowed_AndNonAsciiPathIsPercentEncoded()
    {
        var bytes = new WordDocumentBuilder()
            .AddParagraph(p => p.AddHyperlink("mail", "mailto:someone@example.com").AddHyperlink("accent", "https://example.com/caf\u00e9"))
            .Build();
 
        var targets = Relationships(bytes).Where(r => r.Attribute("Type")!.Value == HyperlinkType).Select(r => r.Attribute("Target")!.Value).ToList();
        Assert.Contains("mailto:someone@example.com", targets);
        Assert.Contains("https://example.com/caf%C3%A9", targets);
    }
 
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not a url")]
    [InlineData("/relative/path")]
    [InlineData("javascript:alert(1)")]
    [InlineData("file:///c:/secret.txt")]
    [InlineData("ftp://example.com/x")]
    public void AddHyperlink_UnsafeOrInvalidUrl_Throws(string url)
        => Assert.Throws<ArgumentException>(() => new WordParagraphBuilder().AddHyperlink("x", url));
 
    [Fact]
    public void AddHyperlink_NullArguments_Throw()
    {
        Assert.Throws<ArgumentNullException>(() => new WordParagraphBuilder().AddHyperlink(null!, "https://example.com"));
        Assert.Throws<ArgumentNullException>(() => new WordParagraphBuilder().AddHyperlink("x", null!));
    }
 
    // --- page breaks ------------------------------------------------------------------------
 
    [Fact]
    public void AddPageBreak_WritesAParagraphWithAPageBreakRunBetweenTheSurroundingParagraphs()
    {
        var bytes = new WordDocumentBuilder().AddParagraph("before").AddPageBreak().AddParagraph("after").Build();
 
        var paragraphs = Load(bytes, "word/document.xml").Descendants(W + "body").Single().Elements(W + "p").ToList();
        Assert.Equal(3, paragraphs.Count);
        var breakRun = paragraphs[1].Element(W + "r")!;
        Assert.Equal("page", breakRun.Element(W + "br")!.Attribute(W + "type")!.Value);
        Assert.Empty(breakRun.Elements(W + "t"));
        Assert.Equal("after", paragraphs[2].Descendants(W + "t").Single().Value);
    }
 
    // --- multi-line text --------------------------------------------------------------------
 
    [Theory]
    [InlineData("first\nsecond")]
    [InlineData("first\r\nsecond")]  // a Windows line ending is one break
    [InlineData("first\rsecond")]
    public void Text_WithANewline_BecomesALineBreakNotAnInvisibleSpace(string text)
    {
        // Word renders a raw newline character inside w:t as a plain space, so the lines would
        // run together - a line break has to be an explicit <w:br/>.
        var bytes = new WordDocumentBuilder().AddParagraph(text).Build();
 
        var run = Load(bytes, "word/document.xml").Descendants(W + "p").Single().Element(W + "r")!;
        Assert.Equal(new[] { "t", "br", "t" }, run.Elements().Select(e => e.Name.LocalName));
        Assert.Equal("first", run.Elements(W + "t").First().Value);
        Assert.Equal("second", run.Elements(W + "t").Last().Value);
        Assert.DoesNotContain(run.Elements(W + "t"), t => t.Value.Contains('\n') || t.Value.Contains('\r'));
    }
 
    [Fact]
    public void Text_WithoutANewline_IsStillASingleTElement()
    {
        var run = Load(new WordDocumentBuilder().AddParagraph("plain").Build(), "word/document.xml")
            .Descendants(W + "p").Single().Element(W + "r")!;
 
        Assert.Equal(new[] { "t" }, run.Elements().Select(e => e.Name.LocalName));
    }
 
    [Fact]
    public void Text_WithBlankLinesAndTrailingNewline_KeepsEveryBreak()
    {
        var run = Load(new WordDocumentBuilder().AddParagraph("a\n\nb\n").Build(), "word/document.xml")
            .Descendants(W + "p").Single().Element(W + "r")!;
 
        // a, br, (empty), br, b, br, (empty)  -> three breaks in total
        Assert.Equal(3, run.Elements(W + "br").Count());
        Assert.Equal(new[] { "a", "", "b", "" }, run.Elements(W + "t").Select(t => t.Value));
    }
 
    [Fact]
    public void ListItemsAndTableCells_WithANewline_AlsoGetLineBreaks()
    {
        var bytes = new WordDocumentBuilder()
            .AddBulletedList("x\ny")
            .AddTable(1, t => t.AddRow("c\nd"))
            .Build();
 
        Assert.Equal(2, Load(bytes, "word/document.xml").Descendants(W + "br").Count());
    }
 
    // --- everything together ----------------------------------------------------------------
 
    [Fact]
    public void DocumentWithEveryRelationshipKind_HasUniqueIdsAndEveryReferenceResolves()
    {
        var png = TestImages.CreatePng(4, 4, withAlpha: false);
        var bytes = new WordDocumentBuilder()
            .SetHeader("Header")
            .SetFooter(f => f.AddPageNumber())
            .AddBulletedList("item")
            .AddImage(png)
            .AddParagraph(p => p.AddHyperlink("link", "https://example.com"))
            .Build();
 
        var relationships = Relationships(bytes).ToList();
        var ids = relationships.Select(r => r.Attribute("Id")!.Value).ToList();
        Assert.Equal(ids.Count, ids.Distinct().Count());
        Assert.Equal(5, ids.Count); // numbering, header, footer, image, hyperlink
 
        var document = Load(bytes, "word/document.xml");
        var referenced = document.Descendants().SelectMany(e => e.Attributes()).Where(a => a.Name.Namespace == R).Select(a => a.Value).ToList();
        Assert.Equal(4, referenced.Count); // header, footer, image embed, hyperlink (numbering is implicit)
        Assert.All(referenced, id => Assert.Contains(id, ids));
 
        using var archive = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        foreach (var target in relationships.Where(r => r.Attribute("TargetMode") == null).Select(r => r.Attribute("Target")!.Value))
            Assert.NotNull(archive.GetEntry($"word/{target}"));
    }
 
    // --- helpers ----------------------------------------------------------------------------
 
    private static XDocument Load(byte[] bytes, string entryName)
    {
        using var archive = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        using var stream = archive.GetEntry(entryName)!.Open();
        return XDocument.Load(stream);
    }
 
    private static List<XElement> Relationships(byte[] bytes)
        => Load(bytes, "word/_rels/document.xml.rels").Descendants(Rel + "Relationship").ToList();
 
    private static XElement SectPr(byte[] bytes) => Load(bytes, "word/document.xml").Descendants(W + "sectPr").Single();
}
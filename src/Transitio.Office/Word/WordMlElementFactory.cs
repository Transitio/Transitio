using System.Globalization;
using System.Xml.Linq;
 
namespace Transitio.Office;
 
// Pure functions mapping the internal block model onto WordprocessingML elements.
internal static class WordMlElementFactory
{
    // `relationships` is only needed when a paragraph contains a hyperlink (its target must be
    // registered so document.xml.rels can carry it). Header/footer paragraphs and table cells are
    // built without one - hyperlinks aren't supported there, and the builders reject them early.
    internal static XElement BuildParagraph(WordParagraphBlock block, WordRelationshipSet? relationships)
    {
        var w = WordXmlNamespaces.W;
        var paragraph = new XElement(w + "p");
 
        var paragraphProperties = BuildParagraphProperties(block.Alignment, block.SpacingBeforeInPoints, block.SpacingAfterInPoints, block.List);
        if (paragraphProperties != null)
            paragraph.Add(paragraphProperties);
 
        foreach (var run in block.Runs)
            paragraph.Add(BuildRun(run, relationships));
 
        return paragraph;
    }
 
    // Returns a w:r for ordinary runs and page breaks, but a w:fldSimple (page-number fields) or
    // w:hyperlink wrapper (links) around one - all valid direct children of w:p.
    internal static XElement BuildRun(WordRun run, WordRelationshipSet? relationships)
    {
        var w = WordXmlNamespaces.W;
 
        if (run.Kind == WordRunKind.PageBreak)
            return new XElement(w + "r", new XElement(w + "br", new XAttribute(w + "type", "page")));
 
        var runElement = new XElement(w + "r");
 
        var runProperties = BuildRunProperties(run);
        if (runProperties != null)
            runElement.Add(runProperties);
 
        // Word shows a raw newline inside w:t as a plain space, so each one (\n, \r\n, or a lone \r)
        // becomes an explicit <w:br/> between pieces of text.
        var pieces = run.Text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        for (var i = 0; i < pieces.Length; i++)
        {
            if (i > 0)
                runElement.Add(new XElement(w + "br"));
            runElement.Add(new XElement(w + "t",
                new XAttribute(XNamespace.Xml + "space", "preserve"),
                pieces[i]));
        }
 
        switch (run.Kind)
        {
            case WordRunKind.PageNumber:
                return new XElement(w + "fldSimple", new XAttribute(w + "instr", " PAGE "), runElement);
            case WordRunKind.PageCount:
                return new XElement(w + "fldSimple", new XAttribute(w + "instr", " NUMPAGES "), runElement);
            case WordRunKind.Hyperlink:
                if (relationships == null)
                    throw new InvalidOperationException("A hyperlink run needs a relationship set to register its target.");
                return new XElement(w + "hyperlink",
                    new XAttribute(WordXmlNamespaces.R + "id", relationships.AddHyperlink(run.HyperlinkUrl!)),
                    new XAttribute(w + "history", "1"),
                    runElement);
            default:
                return runElement;
        }
    }
 
    private static XElement? BuildRunProperties(WordRun run)
    {
        var w = WordXmlNamespaces.W;
        var properties = new List<XElement>();
 
        // CT_RPr requires its children in schema order: rFonts, b, i, ..., color, ..., sz,
        // szCs, ..., u, ... - notably color and sz/szCs come BEFORE u, not after.
        if (run.FontFamily != null)
            properties.Add(new XElement(w + "rFonts", new XAttribute(w + "ascii", run.FontFamily), new XAttribute(w + "hAnsi", run.FontFamily)));
        if (run.Bold)
            properties.Add(new XElement(w + "b"));
        if (run.Italic)
            properties.Add(new XElement(w + "i"));
        if (run.FontColorHex != null)
            properties.Add(new XElement(w + "color", new XAttribute(w + "val", run.FontColorHex)));
        if (run.FontSizeInPoints is { } points)
        {
            var halfPoints = (points * 2).ToString(CultureInfo.InvariantCulture);
            properties.Add(new XElement(w + "sz", new XAttribute(w + "val", halfPoints)));
            properties.Add(new XElement(w + "szCs", new XAttribute(w + "val", halfPoints)));
        }
        if (run.Underline)
            properties.Add(new XElement(w + "u", new XAttribute(w + "val", "single")));
 
        return properties.Count == 0 ? null : new XElement(w + "rPr", properties);
    }
 
    private static XElement? BuildParagraphProperties(
        WordParagraphAlignment alignment, int? spacingBeforeInPoints, int? spacingAfterInPoints, WordListMembership? list)
    {
        var w = WordXmlNamespaces.W;
        var properties = new List<XElement>();
 
        // CT_PPr requires its children in schema order: ..., numPr, ..., spacing, ..., jc, ... -
        // numPr comes before spacing, which comes before jc.
        if (list != null)
        {
            properties.Add(new XElement(w + "numPr",
                new XElement(w + "ilvl", new XAttribute(w + "val", "0")),
                new XElement(w + "numId", new XAttribute(w + "val", list.ListId.ToString(CultureInfo.InvariantCulture)))));
        }
 
        if (spacingBeforeInPoints != null || spacingAfterInPoints != null)
        {
            var spacing = new XElement(w + "spacing");
            if (spacingBeforeInPoints is { } before)
                spacing.Add(new XAttribute(w + "before", PointsToTwips(before).ToString(CultureInfo.InvariantCulture)));
            if (spacingAfterInPoints is { } after)
                spacing.Add(new XAttribute(w + "after", PointsToTwips(after).ToString(CultureInfo.InvariantCulture)));
            properties.Add(spacing);
        }
 
        if (alignment != WordParagraphAlignment.Left)
            properties.Add(new XElement(w + "jc", new XAttribute(w + "val", AlignmentValue(alignment))));
 
        return properties.Count == 0 ? null : new XElement(w + "pPr", properties);
    }
 
    // OOXML's value for "justify" is literally "both", not "justify".
    private static string AlignmentValue(WordParagraphAlignment alignment) => alignment switch
    {
        WordParagraphAlignment.Center => "center",
        WordParagraphAlignment.Right => "right",
        WordParagraphAlignment.Justify => "both",
        _ => "left",
    };
 
    internal static XElement BuildTable(WordTableBlock block)
    {
        var w = WordXmlNamespaces.W;
        var borderWidthEighthsOfPoint = (block.BorderWidthInPoints * 8).ToString(CultureInfo.InvariantCulture);
 
        XElement Border(string name) => new(w + name,
            new XAttribute(w + "val", "single"),
            new XAttribute(w + "sz", borderWidthEighthsOfPoint),
            new XAttribute(w + "space", "0"),
            new XAttribute(w + "color", "000000"));
 
        var tableProperties = new XElement(w + "tblPr",
            new XElement(w + "tblBorders",
                Border("top"), Border("left"), Border("bottom"), Border("right"),
                Border("insideH"), Border("insideV")));
 
        var table = new XElement(w + "tbl", tableProperties);
 
        // w:tblGrid is a REQUIRED child of CT_Tbl, not optional - a table built without calling
        // SetColumnWidths must still get one. Default to evenly dividing a standard Letter page's
        // usable width (8.5in minus 1in margins each side = 6.5in = 468pt) across the columns.
        const int defaultTotalWidthPoints = 468;
        var columnWidths = block.ColumnWidthsInPoints
            ?? Enumerable.Repeat(defaultTotalWidthPoints / block.ColumnCount, block.ColumnCount).ToList();
 
        var grid = new XElement(w + "tblGrid");
        foreach (var width in columnWidths)
            grid.Add(new XElement(w + "gridCol", new XAttribute(w + "w", PointsToTwips(width).ToString(CultureInfo.InvariantCulture))));
        table.Add(grid);
 
        foreach (var row in block.Rows)
        {
            var rowElement = new XElement(w + "tr");
            for (var i = 0; i < row.Cells.Count; i++)
            {
                var cellElement = new XElement(w + "tc",
                    new XElement(w + "tcPr",
                        new XElement(w + "tcW",
                            new XAttribute(w + "w", PointsToTwips(columnWidths[i]).ToString(CultureInfo.InvariantCulture)),
                            new XAttribute(w + "type", "dxa"))));
                cellElement.Add(BuildParagraph(row.Cells[i], relationships: null));
                rowElement.Add(cellElement);
            }
            table.Add(rowElement);
        }
 
        return table;
    }
 
    private const long EmuPerPoint = 12700;
 
    internal static XElement BuildImageParagraph(WordImageBlock block, string relationshipId, int pictureId)
    {
        var w = WordXmlNamespaces.W;
        var wp = WordXmlNamespaces.Wp;
        var a = WordXmlNamespaces.A;
        var pic = WordXmlNamespaces.Pic;
        var r = WordXmlNamespaces.R;
 
        var cx = (long)Math.Round(block.WidthPoints * EmuPerPoint);
        var cy = (long)Math.Round(block.HeightPoints * EmuPerPoint);
        var name = $"Picture {pictureId}";
 
        var drawing = new XElement(w + "drawing",
            new XElement(wp + "inline",
                new XElement(wp + "extent", new XAttribute("cx", cx), new XAttribute("cy", cy)),
                new XElement(wp + "docPr", new XAttribute("id", pictureId), new XAttribute("name", name)),
                new XElement(a + "graphic",
                    new XElement(a + "graphicData",
                        new XAttribute("uri", "http://schemas.openxmlformats.org/drawingml/2006/picture"),
                        new XElement(pic + "pic",
                            new XElement(pic + "nvPicPr",
                                new XElement(pic + "cNvPr", new XAttribute("id", pictureId), new XAttribute("name", name)),
                                new XElement(pic + "cNvPicPr")),
                            new XElement(pic + "blipFill",
                                new XElement(a + "blip", new XAttribute(r + "embed", relationshipId)),
                                new XElement(a + "stretch", new XElement(a + "fillRect"))),
                            new XElement(pic + "spPr",
                                new XElement(a + "xfrm",
                                    new XElement(a + "off", new XAttribute("x", 0), new XAttribute("y", 0)),
                                    new XElement(a + "ext", new XAttribute("cx", cx), new XAttribute("cy", cy))),
                                new XElement(a + "prstGeom", new XAttribute("prst", "rect"), new XElement(a + "avLst"))))))));
 
        return new XElement(w + "p", new XElement(w + "r", drawing));
    }
 
    // CT_SectPr requires header/footer references BEFORE pgSz and pgMar.
    internal static XElement BuildSectPr(WordPageSize pageSize, string? headerRelationshipId, string? footerRelationshipId)
    {
        var w = WordXmlNamespaces.W;
        var (widthTwips, heightTwips) = pageSize switch
        {
            WordPageSize.A4 => (11906, 16838),
            _ => (12240, 15840), // Letter
        };
 
        var sectPr = new XElement(w + "sectPr");
 
        if (headerRelationshipId != null)
        {
            sectPr.Add(new XElement(w + "headerReference",
                new XAttribute(w + "type", "default"),
                new XAttribute(WordXmlNamespaces.R + "id", headerRelationshipId)));
        }
        if (footerRelationshipId != null)
        {
            sectPr.Add(new XElement(w + "footerReference",
                new XAttribute(w + "type", "default"),
                new XAttribute(WordXmlNamespaces.R + "id", footerRelationshipId)));
        }
 
        sectPr.Add(
            new XElement(w + "pgSz",
                new XAttribute(w + "w", widthTwips.ToString(CultureInfo.InvariantCulture)),
                new XAttribute(w + "h", heightTwips.ToString(CultureInfo.InvariantCulture))),
            new XElement(w + "pgMar",
                new XAttribute(w + "top", "1440"),
                new XAttribute(w + "right", "1440"),
                new XAttribute(w + "bottom", "1440"),
                new XAttribute(w + "left", "1440"),
                new XAttribute(w + "header", "720"),
                new XAttribute(w + "footer", "720"),
                new XAttribute(w + "gutter", "0")));
 
        return sectPr;
    }
 
    private static int PointsToTwips(int points) => points * 20;
}
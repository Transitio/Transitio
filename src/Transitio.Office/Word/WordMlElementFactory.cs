using System.Globalization;
using System.Xml.Linq;
 
namespace Transitio.Office;
 
// Pure functions mapping the internal block model onto WordprocessingML elements.
internal static class WordMlElementFactory
{
    internal static XElement BuildParagraph(WordParagraphBlock block)
    {
        var w = WordXmlNamespaces.W;
        var paragraph = new XElement(w + "p");
 
        var paragraphProperties = BuildParagraphProperties(block.Alignment, block.SpacingBeforeInPoints, block.SpacingAfterInPoints);
        if (paragraphProperties != null)
            paragraph.Add(paragraphProperties);
 
        foreach (var run in block.Runs)
            paragraph.Add(BuildRun(run));
 
        return paragraph;
    }
 
    internal static XElement BuildRun(WordRun run)
    {
        var w = WordXmlNamespaces.W;
        var runElement = new XElement(w + "r");
 
        var runProperties = BuildRunProperties(run);
        if (runProperties != null)
            runElement.Add(runProperties);
 
        runElement.Add(new XElement(w + "t",
            new XAttribute(XNamespace.Xml + "space", "preserve"),
            run.Text));
 
        return runElement;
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
 
    private static XElement? BuildParagraphProperties(WordParagraphAlignment alignment, int? spacingBeforeInPoints, int? spacingAfterInPoints)
    {
        var w = WordXmlNamespaces.W;
        var properties = new List<XElement>();
 
        // CT_PPr requires its children in schema order: ..., spacing, ..., jc, ... - spacing
        // comes BEFORE jc, not after.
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
                cellElement.Add(BuildParagraph(row.Cells[i]));
                rowElement.Add(cellElement);
            }
            table.Add(rowElement);
        }
 
        return table;
    }
 
    private const long EmuPerPoint = 12700;
 
    internal static XElement BuildImageParagraph(WordImageBlock block, int relationshipId, int pictureId)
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
                                new XElement(a + "blip", new XAttribute(r + "embed", $"rId{relationshipId}")),
                                new XElement(a + "stretch", new XElement(a + "fillRect"))),
                            new XElement(pic + "spPr",
                                new XElement(a + "xfrm",
                                    new XElement(a + "off", new XAttribute("x", 0), new XAttribute("y", 0)),
                                    new XElement(a + "ext", new XAttribute("cx", cx), new XAttribute("cy", cy))),
                                new XElement(a + "prstGeom", new XAttribute("prst", "rect"), new XElement(a + "avLst"))))))));
 
        return new XElement(w + "p", new XElement(w + "r", drawing));
    }
 
    internal static XElement BuildSectPr(WordPageSize pageSize)
    {
        var w = WordXmlNamespaces.W;
        var (widthTwips, heightTwips) = pageSize switch
        {
            WordPageSize.A4 => (11906, 16838),
            _ => (12240, 15840), // Letter
        };
 
        return new XElement(w + "sectPr",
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
    }
 
    private static int PointsToTwips(int points) => points * 20;
}
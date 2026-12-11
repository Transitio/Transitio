namespace Transitio.Office;
 
/// <summary>
/// Configures the content of a single PDF page. Coordinates are PDF-native: the origin is the
/// page's bottom-left corner, and Y increases upward.
/// </summary>
public sealed class PdfPageBuilder
{
    private readonly PdfPage _page;
 
    internal PdfPageBuilder(PdfPage page)
    {
        _page = page;
    }
 
    /// <summary>Places a single line of text at an absolute position.</summary>
    public PdfPageBuilder AddText(string text, double x, double y, PdfTextStyle? style = null)
    {
        if (text == null)
            throw new ArgumentNullException(nameof(text));
 
        style ??= new PdfTextStyle();
        _page.Ops.Add(new PdfTextOp(text, x, y, style.Font, style.FontSize, style.Color));
        return this;
    }
 
    /// <summary>
    /// Flows <paramref name="text"/> as word-wrapped lines starting at <paramref name="x"/>,
    /// <paramref name="y"/>, wrapping at <paramref name="maxWidth"/> points, and returns the Y
    /// coordinate immediately below the last line written.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// The wrapped text would extend below the bottom of the page (Y &lt; 0). This version does
    /// not auto-paginate - add a new page and continue there instead.
    /// </exception>
    public double AddParagraph(string text, double x, double y, double maxWidth, PdfTextStyle? style = null)
    {
        if (text == null)
            throw new ArgumentNullException(nameof(text));
 
        style ??= new PdfTextStyle();
        var lines = TextLayout.Wrap(text, style.Font, style.FontSize, maxWidth);
        var lineHeight = style.FontSize * style.LineHeight;
 
        var positions = new List<double>(lines.Count);
        var currentY = y;
        foreach (var _ in lines)
        {
            if (currentY < 0)
                throw new InvalidOperationException("The paragraph would overflow below the bottom of the page.");
            positions.Add(currentY);
            currentY -= lineHeight;
        }
 
        for (var i = 0; i < lines.Count; i++)
        {
            if (lines[i].Length > 0) // a blank line (doubled newline) takes up space but draws nothing
                _page.Ops.Add(new PdfTextOp(lines[i], x, positions[i], style.Font, style.FontSize, style.Color));
        }
 
        return currentY;
    }
 
    /// <summary>
    /// Draws a bordered table with fixed column widths and row height, and returns the Y
    /// coordinate immediately below the table.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// The table would extend below the bottom of the page (Y &lt; 0). This version does not
    /// auto-paginate - add a new page and continue there instead.
    /// </exception>
    public double AddTable(PdfTableOptions options)
    {
        if (options == null)
            throw new ArgumentNullException(nameof(options));
        foreach (var row in options.Rows)
        {
            if (row.Count != options.ColumnWidths.Count)
                throw new ArgumentException("Every row must have the same number of cells as there are column widths.", nameof(options));
        }
 
        if (options.AutoRowHeight)
            return AddAutoHeightTable(options);
 
        var totalHeight = options.RowHeight * options.Rows.Count;
        var bottom = options.Y - totalHeight;
        if (bottom < 0)
            throw new InvalidOperationException("The table would overflow below the bottom of the page.");
 
        var totalWidth = options.ColumnWidths.Sum();
 
        _page.Ops.Add(new PdfRectOp(options.X, bottom, totalWidth, totalHeight, options.BorderStyle));
 
        for (var r = 1; r < options.Rows.Count; r++)
        {
            var lineY = options.Y - r * options.RowHeight;
            _page.Ops.Add(new PdfLineOp(options.X, lineY, options.X + totalWidth, lineY, options.BorderStyle));
        }
 
        var columnX = options.X;
        for (var c = 0; c < options.ColumnWidths.Count - 1; c++)
        {
            columnX += options.ColumnWidths[c];
            _page.Ops.Add(new PdfLineOp(columnX, bottom, columnX, options.Y, options.BorderStyle));
        }
 
        for (var r = 0; r < options.Rows.Count; r++)
        {
            var cellX = options.X;
            var cellTopY = options.Y - r * options.RowHeight;
            for (var c = 0; c < options.Rows[r].Count; c++)
            {
                var textX = cellX + options.CellPadding;
                var textY = cellTopY - options.RowHeight + options.CellPadding;
                _page.Ops.Add(new PdfTextOp(options.Rows[r][c], textX, textY,
                    options.CellTextStyle.Font, options.CellTextStyle.FontSize, options.CellTextStyle.Color));
                cellX += options.ColumnWidths[c];
            }
        }
 
        return bottom;
    }
 
    private double AddAutoHeightTable(PdfTableOptions options)
    {
        var rows = PdfTableLayout.Measure(options.ColumnWidths, options.Rows, options.CellTextStyle, options.CellPadding, options.RowHeight);
 
        if (options.Y - rows.Sum(row => row.Height) < 0)
            throw new InvalidOperationException("The table would overflow below the bottom of the page.");
 
        return PdfTableLayout.Draw(_page, options.X, options.Y, options.ColumnWidths, rows,
            options.CellTextStyle, options.BorderStyle, options.CellPadding);
    }
 
    /// <summary>
    /// Places a clickable link: <paramref name="text"/> drawn at <paramref name="x"/>,
    /// <paramref name="y"/> (its baseline), underlined, with the whole text clickable. Unless
    /// <paramref name="style"/> is given the text is link-blue. Only http, https, and mailto URLs
    /// are accepted.
    /// </summary>
    public PdfPageBuilder AddLink(string text, double x, double y, string url, PdfTextStyle? style = null)
    {
        if (text == null)
            throw new ArgumentNullException(nameof(text));
        if (text.Length == 0)
            throw new ArgumentException("Link text must not be empty.", nameof(text));
        var target = OfficeLinkTarget.Normalize(url, nameof(url));
 
        style ??= new PdfTextStyle { Color = PdfColor.FromRgb(5, 99, 193) };
        var width = StandardFonts.MeasureWidth(text, style.Font, style.FontSize);
 
        _page.Ops.Add(new PdfTextOp(text, x, y, style.Font, style.FontSize, style.Color));
 
        var underlineY = y - style.FontSize * 0.12;
        _page.Ops.Add(new PdfLineOp(x, underlineY, x + width, underlineY,
            new PdfShapeStyle { StrokeColor = style.Color, LineWidth = 0.5 }));
 
        // The clickable box spans roughly the glyphs' descent to their cap height.
        _page.Annotations.Add(new PdfLinkAnnotation(x, y - style.FontSize * 0.2, width, style.FontSize, target));
        return this;
    }
 
    /// <summary>
    /// Makes a rectangular area clickable without drawing anything - for example over an image
    /// or a table cell. (<paramref name="x"/>, <paramref name="y"/>) is its bottom-left corner.
    /// </summary>
    public PdfPageBuilder AddLinkArea(double x, double y, double width, double height, string url)
    {
        var target = OfficeLinkTarget.Normalize(url, nameof(url));
        if (!(width > 0) || double.IsInfinity(width))
            throw new ArgumentOutOfRangeException(nameof(width), width, "A link area needs a positive, finite width.");
        if (!(height > 0) || double.IsInfinity(height))
            throw new ArgumentOutOfRangeException(nameof(height), height, "A link area needs a positive, finite height.");
 
        _page.Annotations.Add(new PdfLinkAnnotation(x, y, width, height, target));
        return this;
    }
 
    /// <summary>Draws a stroked and/or filled rectangle.</summary>
    public PdfPageBuilder AddRectangle(double x, double y, double width, double height, PdfShapeStyle? style = null)
    {
        _page.Ops.Add(new PdfRectOp(x, y, width, height, style ?? new PdfShapeStyle()));
        return this;
    }
 
    /// <summary>Draws a straight line between two points.</summary>
    public PdfPageBuilder AddLine(double x1, double y1, double x2, double y2, PdfShapeStyle? style = null)
    {
        _page.Ops.Add(new PdfLineOp(x1, y1, x2, y2, style ?? new PdfShapeStyle()));
        return this;
    }
 
    /// <summary>Places a PNG or JPEG image loaded from <paramref name="path"/>, with its
    /// bottom-left corner at <paramref name="x"/>, <paramref name="y"/>. If
    /// <paramref name="width"/>/<paramref name="height"/> aren't given, the display size defaults
    /// to the image's pixel dimensions at 96 DPI.</summary>
    public PdfPageBuilder AddImage(string path, double x, double y, double? width = null, double? height = null)
    {
        if (path == null)
            throw new ArgumentNullException(nameof(path));
        return AddImage(File.ReadAllBytes(path), x, y, width, height);
    }
 
    /// <summary>Places a PNG or JPEG image read fully from <paramref name="stream"/>.</summary>
    public PdfPageBuilder AddImage(Stream stream, double x, double y, double? width = null, double? height = null)
    {
        if (stream == null)
            throw new ArgumentNullException(nameof(stream));
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return AddImage(memory.ToArray(), x, y, width, height);
    }
 
    /// <summary>Places a PNG or JPEG image, with its bottom-left corner at <paramref name="x"/>, <paramref name="y"/>.</summary>
    public PdfPageBuilder AddImage(byte[] imageBytes, double x, double y, double? width = null, double? height = null)
    {
        if (imageBytes == null)
            throw new ArgumentNullException(nameof(imageBytes));
 
        // Defensive copy - Build()/Save() re-read this array later (possibly more than once),
        // so the caller mutating or reusing their buffer afterward must not corrupt the output.
        imageBytes = (byte[])imageBytes.Clone();
 
        var metadata = OfficeImageReader.ReadMetadata(imageBytes);
        var resolvedWidth = width ?? OfficeImageSizing.PixelsToPoints(metadata.PixelWidth);
        var resolvedHeight = height ?? OfficeImageSizing.PixelsToPoints(metadata.PixelHeight);
        _page.Ops.Add(new PdfImageOp(imageBytes, x, y, resolvedWidth, resolvedHeight));
        return this;
    }
}
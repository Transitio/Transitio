namespace Transitio.Office;
 
/// <summary>
/// Lays content out top to bottom within a page's margins and starts a new page automatically
/// when the next piece doesn't fit - the alternative to placing everything by hand with
/// <see cref="PdfPageBuilder"/>. Obtained from <see cref="PdfDocumentBuilder.AddFlow(Action{PdfFlowBuilder})"/>.
/// </summary>
/// <remarks>
/// Pages are only created when content needs them, so a flow with nothing added contributes no
/// pages. Coordinates are handled for you; text is left-aligned at the left margin.
/// </remarks>
public sealed class PdfFlowBuilder
{
    // Absorbs floating-point drift so content that exactly fills a page isn't pushed to the next.
    private const double Epsilon = 1e-6;
    private const double DefaultSpaceAfter = 6;
 
    private readonly List<PdfPage> _pages;
    private readonly PdfPageSize _size;
    private readonly PdfMargins _margins;
    private PdfPage? _page;
    private double _cursorY;
    private bool _pageIsFresh;
 
    internal PdfFlowBuilder(List<PdfPage> pages, PdfPageSize size, PdfMargins margins)
    {
        _pages = pages;
        _size = size;
        _margins = margins;
    }
 
    private double ContentWidth => _size.WidthPoints - _margins.Left - _margins.Right;
    private double TopLimit => _size.HeightPoints - _margins.Top;
    private double BottomLimit => _margins.Bottom;
    private double ContentHeight => TopLimit - BottomLimit;
 
    /// <summary>
    /// Adds text wrapped to the content width, continuing onto the next page where the page ends.
    /// <paramref name="spaceAfter"/> is the gap, in points, left below it.
    /// </summary>
    public PdfFlowBuilder AddParagraph(string text, PdfTextStyle? style = null, double spaceAfter = DefaultSpaceAfter)
    {
        if (text == null)
            throw new ArgumentNullException(nameof(text));
        ValidateNonNegative(spaceAfter, nameof(spaceAfter));
 
        style ??= new PdfTextStyle();
        var lines = TextLayout.Wrap(text, style.Font, style.FontSize, ContentWidth);
        if (lines.Count == 0)
            return this;
 
        var lineHeight = style.FontSize * style.LineHeight;
        if (lineHeight > ContentHeight + Epsilon)
            throw new InvalidOperationException("The text is too large to fit a single line within the page's margins.");
 
        foreach (var line in lines)
        {
            EnsureSpace(lineHeight);
            // The line box hangs from the cursor, so the baseline sits one font size below it.
            // A blank line (from a doubled newline) takes up space but draws nothing.
            if (line.Length > 0)
                _page!.Ops.Add(new PdfTextOp(line, _margins.Left, _cursorY - style.FontSize, style.Font, style.FontSize, style.Color));
            _cursorY -= lineHeight;
            _pageIsFresh = false;
        }
 
        _cursorY -= spaceAfter;
        return this;
    }
 
    /// <summary>
    /// Leaves a vertical gap. Space that would run past the bottom of a page is dropped rather
    /// than carried onto the next page, and spacing before any content is ignored (use the
    /// margins for that).
    /// </summary>
    public PdfFlowBuilder AddSpacing(double points)
    {
        ValidateNonNegative(points, nameof(points));
        if (_page != null)
            _cursorY -= points;
        return this;
    }
 
    /// <summary>
    /// Ends the current page: whatever is added next starts at the top of a new one. Does nothing
    /// if the current page has no content yet, so it never produces a blank page.
    /// </summary>
    public PdfFlowBuilder AddPageBreak()
    {
        _page = null;
        return this;
    }
 
    /// <summary>
    /// Adds a bordered table whose rows fit their (wrapped) content. When it doesn't fit on the
    /// rest of the page it continues on the next one, always breaking between rows, and repeats
    /// <see cref="PdfFlowTableOptions.HeaderRows"/> at the top of each continuation page.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// A single row (plus the repeated header) is taller than a whole page's content area.
    /// </exception>
    public PdfFlowBuilder AddTable(PdfFlowTableOptions options)
    {
        ValidateTable(options);
 
        var measured = PdfTableLayout.Measure(options.ColumnWidths, options.Rows, options.CellTextStyle,
            options.CellPadding, options.MinimumRowHeight);
        var header = options.HeaderRows > 0 && options.HeaderRows < measured.Count
            ? measured.GetRange(0, options.HeaderRows)
            : new List<PdfMeasuredRow>();
 
        var next = 0;
        var isContinuation = false;
        while (next < measured.Count)
        {
            EnsurePage();
 
            var chunk = new List<PdfMeasuredRow>(isContinuation ? header : new List<PdfMeasuredRow>());
            var used = chunk.Sum(row => row.Height);
            var available = _cursorY - BottomLimit + Epsilon;
 
            var chunkStart = next;
            while (next < measured.Count && used + measured[next].Height <= available)
            {
                chunk.Add(measured[next]);
                used += measured[next].Height;
                next++;
            }
 
            // A chunk must hold at least one body row, and the first one must also hold the whole
            // header. A header stranded alone at the foot of a page (or split across two) would be
            // repeated again on the next page, printing its trailing rows twice.
            var minimumNext = isContinuation ? chunkStart + 1 : header.Count + 1;
            if (next < minimumNext)
            {
                // That much doesn't fit here. On a fresh page it never will.
                if (_pageIsFresh)
                    throw new InvalidOperationException("A table row (with its repeated header) is taller than the page's content area.");
                next = chunkStart;
                StartPage();
                continue;
            }
 
            PdfTableLayout.Draw(_page!, _margins.Left, _cursorY, options.ColumnWidths, chunk,
                options.CellTextStyle, options.BorderStyle, options.CellPadding);
            _cursorY -= used;
            _pageIsFresh = false;
            isContinuation = true;
 
            if (next < measured.Count)
                StartPage();
        }
 
        _cursorY -= options.SpaceAfter;
        return this;
    }
 
    /// <summary>
    /// Adds a PNG or JPEG image loaded from <paramref name="path"/>, left-aligned. Without an
    /// explicit size it is its pixel size at 96 DPI; an image larger than the content area is
    /// scaled down (keeping its proportions) to fit.
    /// </summary>
    public PdfFlowBuilder AddImage(string path, double? width = null, double? height = null)
    {
        if (path == null)
            throw new ArgumentNullException(nameof(path));
        return AddImage(File.ReadAllBytes(path), width, height);
    }
 
    /// <summary>Adds a PNG or JPEG image read fully from <paramref name="stream"/>. See <see cref="AddImage(string, double?, double?)"/>.</summary>
    public PdfFlowBuilder AddImage(Stream stream, double? width = null, double? height = null)
    {
        if (stream == null)
            throw new ArgumentNullException(nameof(stream));
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return AddImage(memory.ToArray(), width, height);
    }
 
    /// <summary>Adds a PNG or JPEG image. See <see cref="AddImage(string, double?, double?)"/>.</summary>
    public PdfFlowBuilder AddImage(byte[] imageBytes, double? width = null, double? height = null)
    {
        if (imageBytes == null)
            throw new ArgumentNullException(nameof(imageBytes));
 
        // Defensive copy - the bytes are read again when the document is written.
        imageBytes = (byte[])imageBytes.Clone();
 
        var metadata = OfficeImageReader.ReadMetadata(imageBytes);
        var resolvedWidth = width ?? OfficeImageSizing.PixelsToPoints(metadata.PixelWidth);
        var resolvedHeight = height ?? OfficeImageSizing.PixelsToPoints(metadata.PixelHeight);
        if (!(resolvedWidth > 0) || double.IsInfinity(resolvedWidth))
            throw new ArgumentOutOfRangeException(nameof(width), resolvedWidth, "An image needs a positive, finite width.");
        if (!(resolvedHeight > 0) || double.IsInfinity(resolvedHeight))
            throw new ArgumentOutOfRangeException(nameof(height), resolvedHeight, "An image needs a positive, finite height.");
 
        var scale = Math.Min(1, Math.Min(ContentWidth / resolvedWidth, ContentHeight / resolvedHeight));
        resolvedWidth *= scale;
        resolvedHeight *= scale;
 
        EnsureSpace(resolvedHeight);
        _page!.Ops.Add(new PdfImageOp(imageBytes, _margins.Left, _cursorY - resolvedHeight, resolvedWidth, resolvedHeight));
        _cursorY -= resolvedHeight + DefaultSpaceAfter;
        _pageIsFresh = false;
        return this;
    }
 
    private void StartPage()
    {
        _page = new PdfPage(_size);
        _pages.Add(_page);
        _cursorY = TopLimit;
        _pageIsFresh = true;
    }
 
    private void EnsurePage()
    {
        if (_page == null)
            StartPage();
    }
 
    // Moves to a fresh page when `height` doesn't fit below the cursor. A fresh page is never
    // left again, so content that is taller than a page can't loop forever.
    private void EnsureSpace(double height)
    {
        EnsurePage();
        if (!_pageIsFresh && _cursorY - height < BottomLimit - Epsilon)
            StartPage();
    }
 
    private void ValidateTable(PdfFlowTableOptions options)
    {
        if (options == null)
            throw new ArgumentNullException(nameof(options));
        if (options.ColumnWidths.Count == 0)
            throw new ArgumentException("A table needs at least one column.", nameof(options));
        if (options.Rows.Count == 0)
            throw new ArgumentException("A table needs at least one row.", nameof(options));
        if (options.ColumnWidths.Any(width => !(width > 0) || double.IsInfinity(width)))
            throw new ArgumentException("Every column width must be a positive, finite number of points.", nameof(options));
        if (options.Rows.Any(row => row.Count != options.ColumnWidths.Count))
            throw new ArgumentException("Every row must have the same number of cells as there are column widths.", nameof(options));
        if (options.HeaderRows < 0 || options.HeaderRows > options.Rows.Count)
            throw new ArgumentException("HeaderRows must be between 0 and the number of rows.", nameof(options));
        ValidateNonNegative(options.CellPadding, nameof(options.CellPadding));
        ValidateNonNegative(options.MinimumRowHeight, nameof(options.MinimumRowHeight));
        ValidateNonNegative(options.SpaceAfter, nameof(options.SpaceAfter));
 
        var totalWidth = options.ColumnWidths.Sum();
        if (totalWidth > ContentWidth + Epsilon)
            throw new ArgumentException(
                $"The columns total {totalWidth:0.##} points but the page's content area is only {ContentWidth:0.##} points wide.", nameof(options));
    }
 
    private static void ValidateNonNegative(double value, string name)
    {
        if (double.IsNaN(value) || double.IsInfinity(value) || value < 0)
            throw new ArgumentOutOfRangeException(name, value, "Must be a finite, non-negative number of points.");
    }
}
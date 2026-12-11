namespace Transitio.Office;
 
/// <summary>
/// Builds a PDF document from scratch, written using only the .NET base class library - no
/// third-party PDF dependency.
/// </summary>
public sealed class PdfDocumentBuilder
{
    private readonly List<PdfPage> _pages = new();
    private PdfRunningText? _header;
    private PdfRunningText? _footer;
 
    /// <summary>Adds a new page to the document and configures it via <paramref name="configure"/>.</summary>
    public PdfDocumentBuilder AddPage(PdfPageSize size, Action<PdfPageBuilder> configure)
    {
        if (configure == null)
            throw new ArgumentNullException(nameof(configure));
 
        var page = new PdfPage(size);
        configure(new PdfPageBuilder(page));
        _pages.Add(page);
        return this;
    }
 
    /// <summary>Adds a new page using <see cref="PdfPageSize.Letter"/> with default margins.</summary>
    public PdfDocumentBuilder AddPage(Action<PdfPageBuilder> configure) => AddPage(PdfPageSize.Letter, configure);
 
    /// <summary>
    /// Adds content laid out top to bottom within <paramref name="margins"/>, starting new pages
    /// automatically as it fills them - no coordinates to manage. Can be mixed freely with
    /// <see cref="AddPage(PdfPageSize, Action{PdfPageBuilder})"/> pages; flowed pages are appended
    /// in order. A flow that adds no content adds no pages.
    /// </summary>
    public PdfDocumentBuilder AddFlow(PdfPageSize size, PdfMargins margins, Action<PdfFlowBuilder> configure)
    {
        if (configure == null)
            throw new ArgumentNullException(nameof(configure));
        if (margins.Left + margins.Right >= size.WidthPoints || margins.Top + margins.Bottom >= size.HeightPoints)
            throw new ArgumentException("The margins leave no room for content on a page of this size.", nameof(margins));
 
        // Collected separately and only appended on success, so a configure callback that throws
        // part-way doesn't leave half a flow behind in the document.
        var flowPages = new List<PdfPage>();
        configure(new PdfFlowBuilder(flowPages, size, margins));
        _pages.AddRange(flowPages);
        return this;
    }
 
    /// <summary>Adds flowed content on <see cref="PdfPageSize.Letter"/> pages with one-inch margins. See
    /// <see cref="AddFlow(PdfPageSize, PdfMargins, Action{PdfFlowBuilder})"/>.</summary>
    public PdfDocumentBuilder AddFlow(Action<PdfFlowBuilder> configure)
        => AddFlow(PdfPageSize.Letter, PdfMargins.Default, configure);
 
    /// <summary>
    /// Sets text drawn near the top of every page. <c>{page}</c> and <c>{pages}</c> in the text
    /// become the page number and the total page count. It sits 36 points below the top edge and is
    /// inset an inch from the sides, positioned by <paramref name="alignment"/>.
    /// </summary>
    public PdfDocumentBuilder SetHeader(string text, PdfTextStyle? style = null, PdfTextAlignment alignment = PdfTextAlignment.Center)
    {
        _header = CreateRunningText(text, style, alignment);
        return this;
    }
 
    /// <summary>
    /// Sets text drawn near the bottom of every page, 36 points above the bottom edge - e.g.
    /// <c>"Page {page} of {pages}"</c>. See <see cref="SetHeader"/> for the placeholders.
    /// </summary>
    public PdfDocumentBuilder SetFooter(string text, PdfTextStyle? style = null, PdfTextAlignment alignment = PdfTextAlignment.Center)
    {
        _footer = CreateRunningText(text, style, alignment);
        return this;
    }
 
    private static PdfRunningText CreateRunningText(string text, PdfTextStyle? style, PdfTextAlignment alignment)
    {
        if (text == null)
            throw new ArgumentNullException(nameof(text));
 
        // Copied now so changing the caller's style object later can't alter an already-set header.
        style ??= new PdfTextStyle { FontSize = 10 };
        return new PdfRunningText(text, style.Font, style.FontSize, style.Color, alignment);
    }
 
    /// <summary>Builds the in-memory PDF document model. Does not write any bytes.</summary>
    public PdfDocument Build()
    {
        if (_pages.Count == 0)
            throw new InvalidOperationException("A document must contain at least one page before it can be built.");
        return new PdfDocument(_pages, _header, _footer);
    }
 
    /// <summary>Builds the document and writes it to <paramref name="path"/>, overwriting if it exists.</summary>
    public void Save(string path)
    {
        // Serialize fully before touching the file - File.Create would truncate an existing
        // destination first, so a failing Build() would otherwise leave behind an empty file.
        using var memory = new MemoryStream();
        Build().WriteTo(memory);
        File.WriteAllBytes(path, memory.ToArray());
    }
 
    /// <summary>Builds the document and writes it to <paramref name="path"/> asynchronously.</summary>
    public async Task SaveAsync(string path, CancellationToken cancellationToken = default)
    {
        using var memory = new MemoryStream();
        Build().WriteTo(memory);
        await File.WriteAllBytesAsync(path, memory.ToArray(), cancellationToken).ConfigureAwait(false);
    }
 
    /// <summary>Builds the document and writes it to <paramref name="stream"/>, without closing it.</summary>
    public void Save(Stream stream)
    {
        if (stream == null)
            throw new ArgumentNullException(nameof(stream));
        Build().WriteTo(stream);
    }
 
    /// <summary>Builds the document and writes it to <paramref name="stream"/> asynchronously, without closing it.</summary>
    public async Task SaveAsync(Stream stream, CancellationToken cancellationToken = default)
    {
        if (stream == null)
            throw new ArgumentNullException(nameof(stream));
        using var memory = new MemoryStream();
        Build().WriteTo(memory);
        await stream.WriteAsync(memory.ToArray(), cancellationToken).ConfigureAwait(false);
    }
}
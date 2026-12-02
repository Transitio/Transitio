namespace Transitio.Office;
 
/// <summary>
/// Builds a PDF document from scratch, written using only the .NET base class library - no
/// third-party PDF dependency.
/// </summary>
public sealed class PdfDocumentBuilder
{
    private readonly List<PdfPage> _pages = new();
 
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
 
    /// <summary>Builds the in-memory PDF document model. Does not write any bytes.</summary>
    public PdfDocument Build()
    {
        if (_pages.Count == 0)
            throw new InvalidOperationException("A document must contain at least one page before it can be built.");
        return new PdfDocument(_pages);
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
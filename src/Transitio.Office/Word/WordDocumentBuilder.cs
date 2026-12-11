namespace Transitio.Office;
 
/// <summary>
/// Builds a WordprocessingML (.docx) document from scratch, written using only the .NET base
/// class library - no third-party or OpenXML SDK dependency.
/// </summary>
public sealed class WordDocumentBuilder
{
    private readonly List<IWordBlock> _blocks = new();
    private WordPageSize _pageSize = WordPageSize.Letter;
    private string? _title;
    private string? _author;
    private WordParagraphBlock? _header;
    private WordParagraphBlock? _footer;
    private int _nextListId = 1;
 
    /// <summary>Sets the document title stored in docProps/core.xml.</summary>
    public WordDocumentBuilder SetTitle(string title)
    {
        if (title == null)
            throw new ArgumentNullException(nameof(title));
        _title = title;
        return this;
    }
 
    /// <summary>Sets the document author stored in docProps/core.xml.</summary>
    public WordDocumentBuilder SetAuthor(string author)
    {
        if (author == null)
            throw new ArgumentNullException(nameof(author));
        _author = author;
        return this;
    }
 
    /// <summary>Sets the page size for the whole document (single section in this version).</summary>
    public WordDocumentBuilder SetPageSize(WordPageSize pageSize)
    {
        _pageSize = pageSize;
        return this;
    }
 
    /// <summary>
    /// Sets a header shown at the top of every page: one paragraph of uniformly formatted text.
    /// Use the <see cref="SetHeader(Action{WordParagraphBuilder})"/> overload for mixed formatting
    /// or page numbers.
    /// </summary>
    public WordDocumentBuilder SetHeader(string text, Action<WordParagraphOptions>? configure = null)
    {
        if (text == null)
            throw new ArgumentNullException(nameof(text));
        _header = CreateParagraph(text, configure);
        return this;
    }
 
    /// <summary>
    /// Sets a header shown at the top of every page, built from independently formatted runs.
    /// Hyperlinks aren't supported inside headers.
    /// </summary>
    public WordDocumentBuilder SetHeader(Action<WordParagraphBuilder> configure)
    {
        _header = CreateHeaderOrFooter(configure, nameof(configure), "header");
        return this;
    }
 
    /// <summary>
    /// Sets a footer shown at the bottom of every page: one paragraph of uniformly formatted text.
    /// Use the <see cref="SetFooter(Action{WordParagraphBuilder})"/> overload for page numbers.
    /// </summary>
    public WordDocumentBuilder SetFooter(string text, Action<WordParagraphOptions>? configure = null)
    {
        if (text == null)
            throw new ArgumentNullException(nameof(text));
        _footer = CreateParagraph(text, configure);
        return this;
    }
 
    /// <summary>
    /// Sets a footer shown at the bottom of every page, built from independently formatted runs
    /// - for example <c>f.AddRun("Page ").AddPageNumber().AddRun(" of ").AddPageCount()</c>.
    /// Hyperlinks aren't supported inside footers.
    /// </summary>
    public WordDocumentBuilder SetFooter(Action<WordParagraphBuilder> configure)
    {
        _footer = CreateHeaderOrFooter(configure, nameof(configure), "footer");
        return this;
    }
 
    /// <summary>
    /// Adds a bulleted list, one paragraph per item. At least one item is required.
    /// </summary>
    public WordDocumentBuilder AddBulletedList(params string[] items) => AddList(items, WordListKind.Bulleted);
 
    /// <summary>
    /// Adds a numbered list (1., 2., 3., ...), one paragraph per item. Every numbered list
    /// starts again at 1. At least one item is required.
    /// </summary>
    public WordDocumentBuilder AddNumberedList(params string[] items) => AddList(items, WordListKind.Numbered);
 
    /// <summary>Starts a new page: whatever is added next appears at the top of the next page.</summary>
    public WordDocumentBuilder AddPageBreak()
    {
        var pageBreak = new WordRun(string.Empty, false, false, false, null, null, null, WordRunKind.PageBreak);
        _blocks.Add(new WordParagraphBlock(new[] { pageBreak }, WordParagraphAlignment.Left, null, null));
        return this;
    }
 
    /// <summary>Adds a paragraph containing a single run of uniformly formatted text.</summary>
    public WordDocumentBuilder AddParagraph(string text, Action<WordParagraphOptions>? configure = null)
    {
        if (text == null)
            throw new ArgumentNullException(nameof(text));
 
        var options = new WordParagraphOptions();
        configure?.Invoke(options);
        _blocks.Add(options.ToParagraphBlock(text));
        return this;
    }
 
    /// <summary>Adds a paragraph built from one or more independently formatted runs.</summary>
    public WordDocumentBuilder AddParagraph(Action<WordParagraphBuilder> configure)
    {
        if (configure == null)
            throw new ArgumentNullException(nameof(configure));
 
        var builder = new WordParagraphBuilder();
        configure(builder);
        _blocks.Add(builder.Build());
        return this;
    }
 
    /// <summary>Adds a simple fixed-column table.</summary>
    public WordDocumentBuilder AddTable(int columnCount, Action<WordTableBuilder> configure)
    {
        if (configure == null)
            throw new ArgumentNullException(nameof(configure));
 
        var builder = new WordTableBuilder(columnCount);
        configure(builder);
        _blocks.Add(builder.Build());
        return this;
    }
 
    /// <summary>Adds a PNG or JPEG image as its own paragraph, loaded from <paramref name="path"/>.
    /// If <paramref name="widthPoints"/>/<paramref name="heightPoints"/> aren't given, the display
    /// size defaults to the image's pixel dimensions at 96 DPI.</summary>
    public WordDocumentBuilder AddImage(string path, double? widthPoints = null, double? heightPoints = null)
    {
        if (path == null)
            throw new ArgumentNullException(nameof(path));
        return AddImage(File.ReadAllBytes(path), widthPoints, heightPoints);
    }
 
    /// <summary>Adds a PNG or JPEG image as its own paragraph, read fully from <paramref name="stream"/>.</summary>
    public WordDocumentBuilder AddImage(Stream stream, double? widthPoints = null, double? heightPoints = null)
    {
        if (stream == null)
            throw new ArgumentNullException(nameof(stream));
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return AddImage(memory.ToArray(), widthPoints, heightPoints);
    }
 
    /// <summary>Adds a PNG or JPEG image as its own paragraph.</summary>
    public WordDocumentBuilder AddImage(byte[] imageBytes, double? widthPoints = null, double? heightPoints = null)
    {
        if (imageBytes == null)
            throw new ArgumentNullException(nameof(imageBytes));
 
        // Defensive copy - Build() re-reads this array later, so the caller mutating or
        // reusing their buffer afterward must not corrupt the output.
        imageBytes = (byte[])imageBytes.Clone();
 
        var metadata = OfficeImageReader.ReadMetadata(imageBytes);
        var width = widthPoints ?? OfficeImageSizing.PixelsToPoints(metadata.PixelWidth);
        var height = heightPoints ?? OfficeImageSizing.PixelsToPoints(metadata.PixelHeight);
        _blocks.Add(new WordImageBlock(imageBytes, metadata.Format, width, height));
        return this;
    }
 
    /// <summary>Builds the document and returns it as an in-memory .docx byte array.</summary>
    public byte[] Build() => WordPackageWriter.Write(_blocks, _pageSize, _title, _author, _header, _footer);
 
    private static WordParagraphBlock CreateParagraph(string text, Action<WordParagraphOptions>? configure)
    {
        var options = new WordParagraphOptions();
        configure?.Invoke(options);
        return options.ToParagraphBlock(text);
    }
 
    private static WordParagraphBlock CreateHeaderOrFooter(Action<WordParagraphBuilder> configure, string parameterName, string kind)
    {
        if (configure == null)
            throw new ArgumentNullException(parameterName);
 
        var builder = new WordParagraphBuilder();
        configure(builder);
        var paragraph = builder.Build();
 
        // A link's target lives in the *document's* relationships; a header/footer is its own part
        // with its own (here unwritten) relationships, so a link there would point at nothing.
        if (paragraph.Runs.Any(run => run.Kind == WordRunKind.Hyperlink))
            throw new NotSupportedException($"Hyperlinks are not supported inside a {kind} in this version.");
 
        return paragraph;
    }
 
    private WordDocumentBuilder AddList(string[] items, WordListKind kind)
    {
        if (items == null)
            throw new ArgumentNullException(nameof(items));
        if (items.Length == 0)
            throw new ArgumentException("A list needs at least one item.", nameof(items));
        if (items.Any(item => item == null))
            throw new ArgumentException("List items must not be null.", nameof(items));
 
        var membership = new WordListMembership(_nextListId++, kind);
        foreach (var item in items)
        {
            var run = new WordRun(item, false, false, false, null, null, null);
            _blocks.Add(new WordParagraphBlock(new[] { run }, WordParagraphAlignment.Left, null, null, membership));
        }
        return this;
    }
 
    /// <summary>Builds the document and writes it to <paramref name="path"/>, overwriting if it exists.</summary>
    public void Save(string path) => File.WriteAllBytes(path, Build());
 
    /// <summary>Builds the document and writes it to <paramref name="path"/> asynchronously.</summary>
    public Task SaveAsync(string path, CancellationToken cancellationToken = default)
        => File.WriteAllBytesAsync(path, Build(), cancellationToken);
 
    /// <summary>Builds the document and writes it to <paramref name="destination"/> without closing it.</summary>
    public void Save(Stream destination)
    {
        if (destination == null)
            throw new ArgumentNullException(nameof(destination));
        var bytes = Build();
        destination.Write(bytes, 0, bytes.Length);
    }
 
    /// <summary>Builds the document and writes it to <paramref name="destination"/> asynchronously, without closing it.</summary>
    public async Task SaveAsync(Stream destination, CancellationToken cancellationToken = default)
    {
        if (destination == null)
            throw new ArgumentNullException(nameof(destination));
        var bytes = Build();
        await destination.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
    }
}
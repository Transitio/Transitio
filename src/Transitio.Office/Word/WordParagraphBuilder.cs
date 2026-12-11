namespace Transitio.Office;
 
/// <summary>Builds a paragraph from one or more independently formatted runs of text.</summary>
public sealed class WordParagraphBuilder
{
    private readonly List<WordRun> _runs = new();
    private WordParagraphAlignment _alignment = WordParagraphAlignment.Left;
    private int? _spacingBeforeInPoints;
    private int? _spacingAfterInPoints;
 
    /// <summary>Adds a run of text with its own formatting to the paragraph.</summary>
    public WordParagraphBuilder AddRun(string text, Action<WordRunOptions>? configure = null)
    {
        if (text == null)
            throw new ArgumentNullException(nameof(text));
 
        var options = new WordRunOptions();
        configure?.Invoke(options);
        _runs.Add(options.ToRun(text));
        return this;
    }
 
    /// <summary>
    /// Adds the current page number (a Word field that Word fills in when it lays the page out).
    /// Typically used in a header or footer: <c>"Page "</c> then <c>AddPageNumber()</c>.
    /// </summary>
    public WordParagraphBuilder AddPageNumber(Action<WordRunOptions>? configure = null)
    {
        var options = new WordRunOptions();
        configure?.Invoke(options);
        _runs.Add(options.ToRun("1", WordRunKind.PageNumber));
        return this;
    }
 
    /// <summary>
    /// Adds the total number of pages in the document (a Word field), e.g. for "Page 2 of 5".
    /// </summary>
    public WordParagraphBuilder AddPageCount(Action<WordRunOptions>? configure = null)
    {
        var options = new WordRunOptions();
        configure?.Invoke(options);
        _runs.Add(options.ToRun("1", WordRunKind.PageCount));
        return this;
    }
 
    /// <summary>
    /// Adds a clickable link. It is shown in the usual link style (blue and underlined) unless
    /// <paramref name="configure"/> overrides that. Only http, https, and mailto URLs are accepted.
    /// Links aren't supported inside headers and footers.
    /// </summary>
    public WordParagraphBuilder AddHyperlink(string text, string url, Action<WordRunOptions>? configure = null)
    {
        if (text == null)
            throw new ArgumentNullException(nameof(text));
        var target = OfficeLinkTarget.Normalize(url, nameof(url));
 
        var options = new WordRunOptions().SetFontColor("0563C1").SetUnderline();
        configure?.Invoke(options);
        _runs.Add(options.ToRun(text, WordRunKind.Hyperlink, target));
        return this;
    }
 
    /// <summary>Sets the alignment for the whole paragraph (shared by all runs in it).</summary>
    public WordParagraphBuilder SetAlignment(WordParagraphAlignment alignment)
    {
        _alignment = alignment;
        return this;
    }
 
    /// <summary>Sets spacing before the paragraph, in points.</summary>
    public WordParagraphBuilder SetSpacingBefore(int points)
    {
        _spacingBeforeInPoints = points;
        return this;
    }
 
    /// <summary>Sets spacing after the paragraph, in points.</summary>
    public WordParagraphBuilder SetSpacingAfter(int points)
    {
        _spacingAfterInPoints = points;
        return this;
    }
 
    internal WordParagraphBlock Build() => new(_runs, _alignment, _spacingBeforeInPoints, _spacingAfterInPoints);
}
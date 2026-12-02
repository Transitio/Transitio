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
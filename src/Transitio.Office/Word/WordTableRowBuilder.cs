namespace Transitio.Office;
 
/// <summary>Builds a single row of a <see cref="WordTableBuilder"/> table, one cell at a time.</summary>
public sealed class WordTableRowBuilder
{
    private readonly List<WordParagraphBlock> _cells = new();
 
    /// <summary>Adds a cell whose content is a single paragraph, built via <paramref name="configure"/>.</summary>
    public WordTableRowBuilder AddCell(string text, Action<WordParagraphOptions>? configure = null)
    {
        if (text == null)
            throw new ArgumentNullException(nameof(text));
 
        var options = new WordParagraphOptions();
        configure?.Invoke(options);
        _cells.Add(options.ToParagraphBlock(text));
        return this;
    }
 
    internal IReadOnlyList<WordParagraphBlock> Cells => _cells;
}
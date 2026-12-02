namespace Transitio.Office;
 
/// <summary>Builds a simple fixed-column-count bordered table for a <see cref="WordDocumentBuilder"/> document.</summary>
public sealed class WordTableBuilder
{
    private readonly int _columnCount;
    private readonly List<WordTableRow> _rows = new();
    private List<int>? _columnWidthsInPoints;
    private int _borderWidthInPoints = 1;
 
    internal WordTableBuilder(int columnCount)
    {
        if (columnCount < 1)
            throw new ArgumentOutOfRangeException(nameof(columnCount), columnCount, "Column count must be 1 or greater.");
        _columnCount = columnCount;
    }
 
    /// <summary>Adds a row; <paramref name="cellTexts"/> length must equal the table's column count.</summary>
    public WordTableBuilder AddRow(params string[] cellTexts)
    {
        if (cellTexts == null)
            throw new ArgumentNullException(nameof(cellTexts));
        if (cellTexts.Length != _columnCount)
            throw new ArgumentException($"Expected {_columnCount} cell(s), got {cellTexts.Length}.", nameof(cellTexts));
 
        var cells = new List<WordParagraphBlock>(cellTexts.Length);
        foreach (var text in cellTexts)
            cells.Add(new WordParagraphOptions().ToParagraphBlock(text));
 
        _rows.Add(new WordTableRow(cells));
        return this;
    }
 
    /// <summary>Adds a row with per-cell formatting control.</summary>
    public WordTableBuilder AddRow(Action<WordTableRowBuilder> configure)
    {
        if (configure == null)
            throw new ArgumentNullException(nameof(configure));
 
        var rowBuilder = new WordTableRowBuilder();
        configure(rowBuilder);
 
        if (rowBuilder.Cells.Count != _columnCount)
            throw new ArgumentException($"Expected {_columnCount} cell(s), got {rowBuilder.Cells.Count}.", nameof(configure));
 
        _rows.Add(new WordTableRow(rowBuilder.Cells));
        return this;
    }
 
    /// <summary>Sets fixed width (in points) for each column; length must equal the column count.</summary>
    public WordTableBuilder SetColumnWidths(params int[] widthsInPoints)
    {
        if (widthsInPoints == null)
            throw new ArgumentNullException(nameof(widthsInPoints));
        if (widthsInPoints.Length != _columnCount)
            throw new ArgumentException($"Expected {_columnCount} width(s), got {widthsInPoints.Length}.", nameof(widthsInPoints));
 
        _columnWidthsInPoints = widthsInPoints.ToList();
        return this;
    }
 
    /// <summary>Sets a single-line border width (in points) applied to all table borders. Default 1pt black.</summary>
    public WordTableBuilder SetBorderWidth(int points)
    {
        _borderWidthInPoints = points;
        return this;
    }
 
    internal WordTableBlock Build() => new(_columnCount, _rows, _columnWidthsInPoints, _borderWidthInPoints);
}
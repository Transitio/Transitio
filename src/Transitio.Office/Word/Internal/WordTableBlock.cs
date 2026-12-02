namespace Transitio.Office;
 
internal sealed class WordTableBlock : IWordBlock
{
    internal WordTableBlock(int columnCount, IReadOnlyList<WordTableRow> rows,
        IReadOnlyList<int>? columnWidthsInPoints, int borderWidthInPoints)
    {
        ColumnCount = columnCount;
        Rows = rows;
        ColumnWidthsInPoints = columnWidthsInPoints;
        BorderWidthInPoints = borderWidthInPoints;
    }
 
    internal int ColumnCount { get; }
    internal IReadOnlyList<WordTableRow> Rows { get; }
    internal IReadOnlyList<int>? ColumnWidthsInPoints { get; }
    internal int BorderWidthInPoints { get; }
}
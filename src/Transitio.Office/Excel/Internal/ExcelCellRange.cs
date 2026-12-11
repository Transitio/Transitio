namespace Transitio.Office;
 
// An inclusive, normalized (top-left <= bottom-right) rectangle of 1-based cells.
internal readonly record struct ExcelCellRange(int FirstRow, int FirstColumn, int LastRow, int LastColumn)
{
    internal long CellCount => (long)(LastRow - FirstRow + 1) * (LastColumn - FirstColumn + 1);
 
    internal bool IsSingleCell => FirstRow == LastRow && FirstColumn == LastColumn;
 
    internal bool Overlaps(ExcelCellRange other)
        => FirstRow <= other.LastRow && other.FirstRow <= LastRow
        && FirstColumn <= other.LastColumn && other.FirstColumn <= LastColumn;
 
    // "A1:C3", or just "A1" for a single cell - the form SpreadsheetML's mergeCell ref uses.
    internal string ToReference()
        => IsSingleCell
            ? ExcelCellReference.ToCellReference(FirstRow, FirstColumn)
            : $"{ExcelCellReference.ToCellReference(FirstRow, FirstColumn)}:{ExcelCellReference.ToCellReference(LastRow, LastColumn)}";
}
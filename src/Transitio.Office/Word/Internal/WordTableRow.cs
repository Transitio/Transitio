namespace Transitio.Office;
 
internal sealed class WordTableRow
{
    internal WordTableRow(IReadOnlyList<WordParagraphBlock> cells)
    {
        Cells = cells;
    }
 
    internal IReadOnlyList<WordParagraphBlock> Cells { get; }
}
namespace Transitio.Office;
 
internal sealed class WordParagraphBlock : IWordBlock
{
    internal WordParagraphBlock(IReadOnlyList<WordRun> runs, WordParagraphAlignment alignment,
        int? spacingBeforeInPoints, int? spacingAfterInPoints, WordListMembership? list = null)
    {
        Runs = runs;
        Alignment = alignment;
        SpacingBeforeInPoints = spacingBeforeInPoints;
        SpacingAfterInPoints = spacingAfterInPoints;
        List = list;
    }
 
    internal IReadOnlyList<WordRun> Runs { get; }
    internal WordParagraphAlignment Alignment { get; }
    internal int? SpacingBeforeInPoints { get; }
    internal int? SpacingAfterInPoints { get; }
    internal WordListMembership? List { get; }
}
namespace Transitio.Office;
 
internal sealed class WordParagraphBlock : IWordBlock
{
    internal WordParagraphBlock(IReadOnlyList<WordRun> runs, WordParagraphAlignment alignment,
        int? spacingBeforeInPoints, int? spacingAfterInPoints)
    {
        Runs = runs;
        Alignment = alignment;
        SpacingBeforeInPoints = spacingBeforeInPoints;
        SpacingAfterInPoints = spacingAfterInPoints;
    }
 
    internal IReadOnlyList<WordRun> Runs { get; }
    internal WordParagraphAlignment Alignment { get; }
    internal int? SpacingBeforeInPoints { get; }
    internal int? SpacingAfterInPoints { get; }
}
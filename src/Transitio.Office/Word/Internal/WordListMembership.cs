namespace Transitio.Office;
 
internal enum WordListKind
{
    Bulleted,
    Numbered,
}
 
// Which list a paragraph belongs to. Each AddBulletedList/AddNumberedList call gets its own
// ListId, which becomes the paragraph's w:numId - a separate w:num per list is what lets every
// numbered list restart at 1 instead of continuing the previous list's count.
internal sealed record WordListMembership(int ListId, WordListKind Kind);
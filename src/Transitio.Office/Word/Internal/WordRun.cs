namespace Transitio.Office;
 
internal sealed class WordRun
{
    internal WordRun(string text, bool bold, bool italic, bool underline,
        int? fontSizeInPoints, string? fontColorHex, string? fontFamily,
        WordRunKind kind = WordRunKind.Text, string? hyperlinkUrl = null)
    {
        Text = text;
        Bold = bold;
        Italic = italic;
        Underline = underline;
        FontSizeInPoints = fontSizeInPoints;
        FontColorHex = fontColorHex;
        FontFamily = fontFamily;
        Kind = kind;
        HyperlinkUrl = hyperlinkUrl;
    }
 
    // For PageNumber/PageCount this is only the placeholder shown until Word computes the field.
    internal string Text { get; }
    internal bool Bold { get; }
    internal bool Italic { get; }
    internal bool Underline { get; }
    internal int? FontSizeInPoints { get; }
    internal string? FontColorHex { get; }
    internal string? FontFamily { get; }
    internal WordRunKind Kind { get; }
    internal string? HyperlinkUrl { get; }
}
namespace Transitio.Office;
 
internal sealed class WordRun
{
    internal WordRun(string text, bool bold, bool italic, bool underline,
        int? fontSizeInPoints, string? fontColorHex, string? fontFamily)
    {
        Text = text;
        Bold = bold;
        Italic = italic;
        Underline = underline;
        FontSizeInPoints = fontSizeInPoints;
        FontColorHex = fontColorHex;
        FontFamily = fontFamily;
    }
 
    internal string Text { get; }
    internal bool Bold { get; }
    internal bool Italic { get; }
    internal bool Underline { get; }
    internal int? FontSizeInPoints { get; }
    internal string? FontColorHex { get; }
    internal string? FontFamily { get; }
}
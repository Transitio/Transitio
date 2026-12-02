namespace Transitio.Office;
 
// Greedy word-wrap using real glyph widths from StandardFonts, not a monospace guess.
internal static class TextLayout
{
    internal static List<string> Wrap(string text, PdfStandardFont font, double fontSize, double maxWidth)
    {
        var lines = new List<string>();
        if (string.IsNullOrEmpty(text))
            return lines;
 
        var words = text.Split(' ');
        var currentLine = string.Empty;
 
        foreach (var word in words)
        {
            var candidate = currentLine.Length == 0 ? word : $"{currentLine} {word}";
            if (StandardFonts.MeasureWidth(candidate, font, fontSize) <= maxWidth || currentLine.Length == 0)
            {
                // currentLine.Length == 0 also covers a single word wider than maxWidth: it is
                // placed on its own line unbroken rather than character-split (no hyphenation
                // in this version).
                currentLine = candidate;
            }
            else
            {
                lines.Add(currentLine);
                currentLine = word;
            }
        }
 
        if (currentLine.Length > 0)
            lines.Add(currentLine);
 
        return lines;
    }
}
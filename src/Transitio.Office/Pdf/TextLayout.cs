namespace Transitio.Office;
 
// Greedy word-wrap using real glyph widths from StandardFonts, not a monospace guess.
internal static class TextLayout
{
    internal static List<string> Wrap(string text, PdfStandardFont font, double fontSize, double maxWidth)
    {
        var lines = new List<string>();
        if (string.IsNullOrEmpty(text))
            return lines;
 
        // A newline (\n, \r\n, or a lone \r) is a hard line break. A raw newline character left
        // inside a PDF string draws nothing, so the lines on either side would simply run together.
        // Each line is wrapped on its own; an empty one is kept as a blank line.
        foreach (var paragraph in text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
            WrapParagraph(paragraph, font, fontSize, maxWidth, lines);
 
        return lines;
    }
 
    private static void WrapParagraph(string paragraph, PdfStandardFont font, double fontSize, double maxWidth, List<string> lines)
    {
        if (paragraph.Length == 0)
        {
            lines.Add(string.Empty);
            return;
        }
 
        var words = paragraph.Split(' ');
        var currentLine = string.Empty;
        var linesBefore = lines.Count;
 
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
        else if (lines.Count == linesBefore)
            lines.Add(string.Empty); // a line of nothing but spaces is still a (blank) line
    }
}
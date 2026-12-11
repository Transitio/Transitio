namespace Transitio.Office;
 
/// <summary>Formatting options for a single-run paragraph added via <see cref="WordDocumentBuilder.AddParagraph(string, Action{WordParagraphOptions})"/>.</summary>
public sealed class WordParagraphOptions
{
    internal bool Bold { get; private set; }
    internal bool Italic { get; private set; }
    internal bool Underline { get; private set; }
    internal int? FontSizeInPoints { get; private set; }
    internal string? FontColorHex { get; private set; }
    internal string? FontFamily { get; private set; }
    internal WordParagraphAlignment Alignment { get; private set; } = WordParagraphAlignment.Left;
    internal int? SpacingBeforeInPoints { get; private set; }
    internal int? SpacingAfterInPoints { get; private set; }
 
    /// <summary>Sets whether the text is bold.</summary>
    public WordParagraphOptions SetBold(bool value = true)
    {
        Bold = value;
        return this;
    }
 
    /// <summary>Sets whether the text is italic.</summary>
    public WordParagraphOptions SetItalic(bool value = true)
    {
        Italic = value;
        return this;
    }
 
    /// <summary>Sets whether the text is underlined.</summary>
    public WordParagraphOptions SetUnderline(bool value = true)
    {
        Underline = value;
        return this;
    }
 
    /// <summary>Sets the text's font size, in points.</summary>
    public WordParagraphOptions SetFontSize(int points)
    {
        FontSizeInPoints = points;
        return this;
    }
 
    /// <summary>Sets the text's font color as a 6-digit hex RGB value, e.g. "FF0000" or "#FF0000"
    /// (a leading "#" is accepted and stripped automatically).</summary>
    public WordParagraphOptions SetFontColor(string hexRgb)
    {
        if (hexRgb == null)
            throw new ArgumentNullException(nameof(hexRgb));
        FontColorHex = OfficeHexColor.Normalize(hexRgb);
        return this;
    }
 
    /// <summary>Sets the text's font family name (e.g. "Calibri").</summary>
    public WordParagraphOptions SetFontFamily(string fontFamily)
    {
        if (fontFamily == null)
            throw new ArgumentNullException(nameof(fontFamily));
        FontFamily = fontFamily;
        return this;
    }
 
    /// <summary>Sets the paragraph's horizontal alignment.</summary>
    public WordParagraphOptions SetAlignment(WordParagraphAlignment alignment)
    {
        Alignment = alignment;
        return this;
    }
 
    /// <summary>Sets spacing before the paragraph, in points.</summary>
    public WordParagraphOptions SetSpacingBefore(int points)
    {
        SpacingBeforeInPoints = points;
        return this;
    }
 
    /// <summary>Sets spacing after the paragraph, in points.</summary>
    public WordParagraphOptions SetSpacingAfter(int points)
    {
        SpacingAfterInPoints = points;
        return this;
    }
 
    internal WordParagraphBlock ToParagraphBlock(string text)
    {
        var run = new WordRun(text, Bold, Italic, Underline, FontSizeInPoints, FontColorHex, FontFamily);
        return new WordParagraphBlock(new[] { run }, Alignment, SpacingBeforeInPoints, SpacingAfterInPoints);
    }
}
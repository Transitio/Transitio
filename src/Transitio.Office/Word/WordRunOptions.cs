namespace Transitio.Office;
 
/// <summary>Formatting options for a single run of text within a Word paragraph.</summary>
public sealed class WordRunOptions
{
    internal bool Bold { get; private set; }
    internal bool Italic { get; private set; }
    internal bool Underline { get; private set; }
    internal int? FontSizeInPoints { get; private set; }
    internal string? FontColorHex { get; private set; }
    internal string? FontFamily { get; private set; }
 
    /// <summary>Sets whether the run is bold.</summary>
    public WordRunOptions SetBold(bool value = true)
    {
        Bold = value;
        return this;
    }
 
    /// <summary>Sets whether the run is italic.</summary>
    public WordRunOptions SetItalic(bool value = true)
    {
        Italic = value;
        return this;
    }
 
    /// <summary>Sets whether the run is underlined.</summary>
    public WordRunOptions SetUnderline(bool value = true)
    {
        Underline = value;
        return this;
    }
 
    /// <summary>Sets the run's font size, in points.</summary>
    public WordRunOptions SetFontSize(int points)
    {
        FontSizeInPoints = points;
        return this;
    }
 
    /// <summary>Sets the run's font color as a 6-digit hex RGB value, e.g. "FF0000" or "#FF0000"
    /// (a leading "#" is accepted and stripped automatically).</summary>
    public WordRunOptions SetFontColor(string hexRgb)
    {
        if (hexRgb == null)
            throw new ArgumentNullException(nameof(hexRgb));
        FontColorHex = OfficeHexColor.Normalize(hexRgb);
        return this;
    }
 
    /// <summary>Sets the run's font family name (e.g. "Calibri").</summary>
    public WordRunOptions SetFontFamily(string fontFamily)
    {
        if (fontFamily == null)
            throw new ArgumentNullException(nameof(fontFamily));
        FontFamily = fontFamily;
        return this;
    }
 
    internal WordRun ToRun(string text, WordRunKind kind = WordRunKind.Text, string? hyperlinkUrl = null)
        => new(text, Bold, Italic, Underline, FontSizeInPoints, FontColorHex, FontFamily, kind, hyperlinkUrl);
}
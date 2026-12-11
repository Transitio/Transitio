namespace Transitio.Office;
 
/// <summary>
/// Formatting for one cell, configured via <see cref="ExcelSheetBuilder.SetStyle(int, int, Action{ExcelCellStyle})"/>.
/// Calling <c>SetStyle</c> again on the same cell adds to (rather than replaces) its existing
/// style, so a whole-row style and a single-cell override combine.
/// </summary>
public sealed class ExcelCellStyle
{
    internal bool Bold { get; private set; }
    internal bool Italic { get; private set; }
    internal double? FontSizeInPoints { get; private set; }
    internal string? FontColorHex { get; private set; }
    internal string? FillColorHex { get; private set; }
    internal bool Borders { get; private set; }
    internal string? NumberFormat { get; private set; }
    internal ExcelHorizontalAlignment? HorizontalAlignment { get; private set; }
    internal bool WrapText { get; private set; }
 
    /// <summary>Sets whether the cell's text is bold.</summary>
    public ExcelCellStyle SetBold(bool value = true)
    {
        Bold = value;
        return this;
    }
 
    /// <summary>Sets whether the cell's text is italic.</summary>
    public ExcelCellStyle SetItalic(bool value = true)
    {
        Italic = value;
        return this;
    }
 
    /// <summary>Sets the font size, in points.</summary>
    public ExcelCellStyle SetFontSize(double points)
    {
        if (double.IsNaN(points) || points < ExcelLimits.MinFontSize || points > ExcelLimits.MaxFontSize)
            throw new ArgumentOutOfRangeException(nameof(points), points,
                $"Font size must be between {ExcelLimits.MinFontSize} and {ExcelLimits.MaxFontSize} points.");
        FontSizeInPoints = points;
        return this;
    }
 
    /// <summary>Sets the font color as a 6-digit hex RGB value, e.g. "FF0000" or "#FF0000".</summary>
    public ExcelCellStyle SetFontColor(string hexRgb)
    {
        if (hexRgb == null)
            throw new ArgumentNullException(nameof(hexRgb));
        FontColorHex = OfficeHexColor.Normalize(hexRgb).ToUpperInvariant();
        return this;
    }
 
    /// <summary>Sets a solid background fill as a 6-digit hex RGB value, e.g. "FFFF00" or "#FFFF00".</summary>
    public ExcelCellStyle SetFill(string hexRgb)
    {
        if (hexRgb == null)
            throw new ArgumentNullException(nameof(hexRgb));
        FillColorHex = OfficeHexColor.Normalize(hexRgb).ToUpperInvariant();
        return this;
    }
 
    /// <summary>Draws a thin border on all four sides of the cell.</summary>
    public ExcelCellStyle SetBorders(bool value = true)
    {
        Borders = value;
        return this;
    }
 
    /// <summary>Sets the number format, e.g. "0.00", "#,##0", "0%", or "yyyy-mm-dd".</summary>
    public ExcelCellStyle SetNumberFormat(string formatCode)
    {
        if (formatCode == null)
            throw new ArgumentNullException(nameof(formatCode));
        if (string.IsNullOrWhiteSpace(formatCode))
            throw new ArgumentException("Number format must not be empty.", nameof(formatCode));
        if (formatCode.Length > ExcelLimits.MaxNumberFormatLength)
            throw new ArgumentException(
                $"Excel number formats are limited to {ExcelLimits.MaxNumberFormatLength} characters; this one has {formatCode.Length}.", nameof(formatCode));
        NumberFormat = formatCode;
        return this;
    }
 
    /// <summary>Sets the horizontal alignment of the cell's content.</summary>
    public ExcelCellStyle SetHorizontalAlignment(ExcelHorizontalAlignment alignment)
    {
        HorizontalAlignment = alignment;
        return this;
    }
 
    /// <summary>Sets whether long text wraps onto multiple lines within the cell.</summary>
    public ExcelCellStyle SetWrapText(bool value = true)
    {
        WrapText = value;
        return this;
    }
 
    internal ExcelStyleSpec ToSpec() => new(
        Bold, Italic, FontSizeInPoints, FontColorHex, FillColorHex, Borders, NumberFormat, HorizontalAlignment, WrapText);
}
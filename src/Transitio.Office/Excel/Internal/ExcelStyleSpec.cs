namespace Transitio.Office;
 
// Immutable, value-comparable snapshot of an ExcelCellStyle - this is what the style registry
// dedupes on, so two cells configured identically share one cellXfs entry.
internal sealed record ExcelStyleSpec(
    bool Bold,
    bool Italic,
    double? FontSizeInPoints,
    string? FontColorHex,
    string? FillColorHex,
    bool Borders,
    string? NumberFormat,
    ExcelHorizontalAlignment? HorizontalAlignment,
    bool WrapText)
{
    internal static readonly ExcelStyleSpec Default = new(false, false, null, null, null, false, null, null, false);
 
    internal const string DefaultDateFormat = "yyyy-mm-dd";
}
namespace Transitio.Office;
 
internal static class ExcelLimits
{
    internal const int MaxRow = 1_048_576;
    internal const int MaxColumn = 16_384;
 
    // Excel's own ceilings for column width (in characters) and row height (in points).
    internal const double MaxColumnWidth = 255;
    internal const double MaxRowHeight = 409.5;
 
    // Limits Excel itself enforces. A file that exceeds one isn't rejected by the XML schema -
    // Excel opens it with a "found a problem with some content, repair?" prompt - so catch them here.
    internal const int MaxCellTextLength = 32_767;
    internal const int MaxFormulaLength = 8_192;
    internal const int MaxNumberFormatLength = 255;
 
    // Total cell formats (cellXfs, including the built-in default) an .xlsx may hold.
    internal const int MaxCellFormats = 64_000;
    internal const double MinFontSize = 1;
    internal const double MaxFontSize = 409;
 
    // Styling a range stores one style entry per cell, so an unbounded range like "A1:XFD1048576"
    // would try to allocate ~17 billion entries. Reject it up front instead of running out of memory.
    internal const long MaxStyledRangeCells = 100_000;
}
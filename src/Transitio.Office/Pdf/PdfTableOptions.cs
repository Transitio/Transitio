namespace Transitio.Office;
 
/// <summary>Configures a fixed-column-width bordered table drawn via <see cref="PdfPageBuilder.AddTable"/>.</summary>
public sealed class PdfTableOptions
{
    /// <summary>X coordinate of the table's left edge, in PDF points from the page's left edge.</summary>
    public double X { get; set; }
 
    /// <summary>Y coordinate of the table's top edge, in PDF points from the page's bottom edge.</summary>
    public double Y { get; set; }
 
    public required IReadOnlyList<double> ColumnWidths { get; set; }
 
    public required IReadOnlyList<IReadOnlyList<string>> Rows { get; set; }
 
    /// <summary>Height applied to every row, in points. With <see cref="AutoRowHeight"/> off (the
    /// default) this is the exact height; with it on, it is the minimum.</summary>
    public double RowHeight { get; set; } = 20;
 
    /// <summary>When <see langword="true"/>, each cell's text is wrapped to its column width and
    /// every row grows to fit its tallest cell (never below <see cref="RowHeight"/>). Text is then
    /// aligned to the top of its cell. Off by default, which keeps the original fixed-height,
    /// single-line layout.</summary>
    public bool AutoRowHeight { get; set; }
 
    public PdfTextStyle CellTextStyle { get; set; } = new();
 
    public PdfShapeStyle BorderStyle { get; set; } = new();
 
    public double CellPadding { get; set; } = 4;
}
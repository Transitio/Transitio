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
 
    /// <summary>Fixed height applied to every row, in points. This version does not measure
    /// cell content to auto-size row height.</summary>
    public double RowHeight { get; set; } = 20;
 
    public PdfTextStyle CellTextStyle { get; set; } = new();
 
    public PdfShapeStyle BorderStyle { get; set; } = new();
 
    public double CellPadding { get; set; } = 4;
}
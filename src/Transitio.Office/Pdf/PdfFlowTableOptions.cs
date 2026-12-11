namespace Transitio.Office;
 
/// <summary>
/// Configures a bordered table added through <see cref="PdfFlowBuilder.AddTable"/>. Unlike
/// <see cref="PdfTableOptions"/> there is no X/Y: the table is placed at the flow's current
/// position, row heights always fit their content, and it continues onto further pages as needed.
/// </summary>
public sealed class PdfFlowTableOptions
{
    public required IReadOnlyList<double> ColumnWidths { get; set; }
 
    public required IReadOnlyList<IReadOnlyList<string>> Rows { get; set; }
 
    /// <summary>The smallest a row may be, in points.</summary>
    public double MinimumRowHeight { get; set; } = 20;
 
    /// <summary>How many leading rows form a header that is repeated at the top of every page the
    /// table continues onto. 0 (the default) repeats nothing.</summary>
    public int HeaderRows { get; set; }
 
    public PdfTextStyle CellTextStyle { get; set; } = new();
 
    public PdfShapeStyle BorderStyle { get; set; } = new();
 
    public double CellPadding { get; set; } = 4;
 
    /// <summary>Vertical gap left below the table, in points.</summary>
    public double SpaceAfter { get; set; } = 6;
}
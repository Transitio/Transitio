namespace Transitio.Office;
 
/// <summary>Stroke/fill options for rectangles and lines on a PDF page.</summary>
public sealed class PdfShapeStyle
{
    public PdfColor? StrokeColor { get; set; } = PdfColor.Black;
    public double LineWidth { get; set; } = 1;
 
    /// <summary><see langword="null"/> means the shape is not filled.</summary>
    public PdfColor? FillColor { get; set; }
}
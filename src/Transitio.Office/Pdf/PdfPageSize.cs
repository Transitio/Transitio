namespace Transitio.Office;
 
/// <summary>A page size, in PDF points (1/72 inch), for a <see cref="PdfDocumentBuilder"/> page.</summary>
public readonly struct PdfPageSize
{
    public PdfPageSize(double widthPoints, double heightPoints)
    {
        WidthPoints = widthPoints;
        HeightPoints = heightPoints;
    }
 
    public double WidthPoints { get; }
    public double HeightPoints { get; }
 
    public static PdfPageSize Letter => new(612, 792);
    public static PdfPageSize A4 => new(595.28, 841.89);
}
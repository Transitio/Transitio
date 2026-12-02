namespace Transitio.Office;
 
internal sealed class PdfLineOp : IPdfContentOp
{
    internal PdfLineOp(double x1, double y1, double x2, double y2, PdfShapeStyle style)
    {
        X1 = x1;
        Y1 = y1;
        X2 = x2;
        Y2 = y2;
        Style = style;
    }
 
    internal double X1 { get; }
    internal double Y1 { get; }
    internal double X2 { get; }
    internal double Y2 { get; }
    internal PdfShapeStyle Style { get; }
}
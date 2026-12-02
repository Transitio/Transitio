namespace Transitio.Office;
 
internal sealed class PdfRectOp : IPdfContentOp
{
    internal PdfRectOp(double x, double y, double width, double height, PdfShapeStyle style)
    {
        X = x;
        Y = y;
        Width = width;
        Height = height;
        Style = style;
    }
 
    internal double X { get; }
    internal double Y { get; }
    internal double Width { get; }
    internal double Height { get; }
    internal PdfShapeStyle Style { get; }
}
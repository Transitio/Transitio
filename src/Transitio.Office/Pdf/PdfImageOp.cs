namespace Transitio.Office;
 
internal sealed class PdfImageOp : IPdfContentOp
{
    internal PdfImageOp(byte[] imageBytes, double x, double y, double width, double height)
    {
        ImageBytes = imageBytes;
        X = x;
        Y = y;
        Width = width;
        Height = height;
    }
 
    internal byte[] ImageBytes { get; }
    internal double X { get; }
    internal double Y { get; }
    internal double Width { get; }
    internal double Height { get; }
}
namespace Transitio.Office;
 
internal sealed class PdfTextOp : IPdfContentOp
{
    internal PdfTextOp(string text, double x, double y, PdfStandardFont font, double fontSize, PdfColor color)
    {
        Text = text;
        X = x;
        Y = y;
        Font = font;
        FontSize = fontSize;
        Color = color;
    }
 
    internal string Text { get; }
    internal double X { get; }
    internal double Y { get; }
    internal PdfStandardFont Font { get; }
    internal double FontSize { get; }
    internal PdfColor Color { get; }
}
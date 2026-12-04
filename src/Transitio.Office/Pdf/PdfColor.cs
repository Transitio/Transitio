namespace Transitio.Office;
 
/// <summary>An RGB color with components in the 0-1 range, as used by PDF color operators.</summary>
public readonly struct PdfColor
{
    public PdfColor(double r, double g, double b)
    {
        R = r;
        G = g;
        B = b;
    }
 
    public double R { get; }
    public double G { get; }
    public double B { get; }
 
    public static PdfColor Black => new(0, 0, 0);
    public static PdfColor White => new(1, 1, 1);
    public static PdfColor White => new(1, 1, 1);
 
    public static PdfColor FromRgb(byte r, byte g, byte b) => new(r / 255.0, g / 255.0, b / 255.0);
}

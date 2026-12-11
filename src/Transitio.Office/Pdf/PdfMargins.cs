namespace Transitio.Office;
 
/// <summary>Page margins, in PDF points (72 points = 1 inch), for flowed content.</summary>
public readonly struct PdfMargins
{
    public PdfMargins(double all) : this(all, all, all, all)
    {
    }
 
    public PdfMargins(double left, double top, double right, double bottom)
    {
        Validate(left, nameof(left));
        Validate(top, nameof(top));
        Validate(right, nameof(right));
        Validate(bottom, nameof(bottom));
        Left = left;
        Top = top;
        Right = right;
        Bottom = bottom;
    }
 
    public double Left { get; }
    public double Top { get; }
    public double Right { get; }
    public double Bottom { get; }
 
    /// <summary>One inch on every side.</summary>
    public static PdfMargins Default => new(72);
 
    private static void Validate(double value, string name)
    {
        if (double.IsNaN(value) || double.IsInfinity(value) || value < 0)
            throw new ArgumentOutOfRangeException(name, value, "A margin must be a finite, non-negative number of points.");
    }
}
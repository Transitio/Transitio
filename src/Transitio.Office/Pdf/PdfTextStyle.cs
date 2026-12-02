namespace Transitio.Office;
 
/// <summary>Font and color options for a run of text on a PDF page.</summary>
public sealed class PdfTextStyle
{
    public PdfStandardFont Font { get; set; } = PdfStandardFont.Helvetica;
    public double FontSize { get; set; } = 12;
    public PdfColor Color { get; set; } = PdfColor.Black;
 
    /// <summary>Line spacing multiplier applied to <see cref="FontSize"/> for wrapped
    /// paragraphs. Ignored by <see cref="PdfPageBuilder.AddText"/>.</summary>
    public double LineHeight { get; set; } = 1.2;
}
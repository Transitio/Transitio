using System.Text;
 
namespace Transitio.Office;
 
// Emits the raw content-stream operator syntax (BT/ET, Tf, Td, Tj, re, S/f/B, m/l, rg/RG, w)
// for a page's recorded operations, in order.
internal static class PdfContentStreamWriter
{
    internal static string Build(IReadOnlyList<IPdfContentOp> ops, IReadOnlyDictionary<byte[], int> imageIndexes)
    {
        var sb = new StringBuilder();
        foreach (var op in ops)
        {
            switch (op)
            {
                case PdfTextOp text:
                    WriteTextOp(sb, text);
                    break;
                case PdfRectOp rect:
                    WriteRectOp(sb, rect);
                    break;
                case PdfLineOp line:
                    WriteLineOp(sb, line);
                    break;
                case PdfImageOp image:
                    WriteImageOp(sb, image, imageIndexes[image.ImageBytes]);
                    break;
            }
        }
        return sb.ToString();
    }
 
    private static void WriteImageOp(StringBuilder sb, PdfImageOp op, int imageIndex)
    {
        // Images are unit-square XObjects - placement/scaling is done entirely via the CTM set
        // by `cm`, then restored, so this op doesn't affect any op that follows it.
        sb.Append("q\n");
        sb.Append(Num(op.Width)).Append(" 0 0 ").Append(Num(op.Height)).Append(' ')
          .Append(Num(op.X)).Append(' ').Append(Num(op.Y)).Append(" cm\n");
        sb.Append("/Im").Append(imageIndex).Append(" Do\n");
        sb.Append("Q\n");
    }
 
    private static void WriteTextOp(StringBuilder sb, PdfTextOp op)
    {
        WriteFillColor(sb, op.Color);
        sb.Append("BT\n");
        sb.Append('/').Append(StandardFonts.BaseFontName(op.Font)).Append(' ').Append(Num(op.FontSize)).Append(" Tf\n");
        sb.Append(Num(op.X)).Append(' ').Append(Num(op.Y)).Append(" Td\n");
        sb.Append('(').Append(PdfSyntax.EscapeLiteralString(op.Text)).Append(") Tj\n");
        sb.Append("ET\n");
    }
 
    private static void WriteRectOp(StringBuilder sb, PdfRectOp op)
    {
        var hasStroke = op.Style.StrokeColor != null;
        var hasFill = op.Style.FillColor != null;
        if (!hasStroke && !hasFill)
            return;
 
        if (hasFill)
            WriteFillColor(sb, op.Style.FillColor!.Value);
        if (hasStroke)
        {
            WriteStrokeColor(sb, op.Style.StrokeColor!.Value);
            sb.Append(Num(op.Style.LineWidth)).Append(" w\n");
        }
 
        sb.Append(Num(op.X)).Append(' ').Append(Num(op.Y)).Append(' ')
          .Append(Num(op.Width)).Append(' ').Append(Num(op.Height)).Append(" re\n");
 
        sb.Append(hasStroke && hasFill ? "B\n" : hasFill ? "f\n" : "S\n");
    }
 
    private static void WriteLineOp(StringBuilder sb, PdfLineOp op)
    {
        var color = op.Style.StrokeColor ?? PdfColor.Black;
        WriteStrokeColor(sb, color);
        sb.Append(Num(op.Style.LineWidth)).Append(" w\n");
        sb.Append(Num(op.X1)).Append(' ').Append(Num(op.Y1)).Append(" m\n");
        sb.Append(Num(op.X2)).Append(' ').Append(Num(op.Y2)).Append(" l\n");
        sb.Append("S\n");
    }
 
    private static void WriteFillColor(StringBuilder sb, PdfColor color)
        => sb.Append(Num(color.R)).Append(' ').Append(Num(color.G)).Append(' ').Append(Num(color.B)).Append(" rg\n");
 
    private static void WriteStrokeColor(StringBuilder sb, PdfColor color)
        => sb.Append(Num(color.R)).Append(' ').Append(Num(color.G)).Append(' ').Append(Num(color.B)).Append(" RG\n");
 
    private static string Num(double value) => PdfSyntax.FormatNumber(value);
}
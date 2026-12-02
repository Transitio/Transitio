using System.Globalization;
using System.Text;
 
namespace Transitio.Office;
 
// Low-level PDF text syntax helpers: literal-string escaping and invariant-culture number
// formatting (PDF numbers always use '.' and never a thousands separator).
internal static class PdfSyntax
{
    internal static string EscapeLiteralString(string text)
    {
        var builder = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            switch (c)
            {
                case '(':
                    builder.Append("\\(");
                    break;
                case ')':
                    builder.Append("\\)");
                    break;
                case '\\':
                    builder.Append("\\\\");
                    break;
                default:
                    // Restrict to WinAnsi/Latin-1-range characters in this version; anything
                    // else is replaced rather than corrupting the byte stream or throwing.
                    builder.Append(c <= 255 ? c : '?');
                    break;
            }
        }
        return builder.ToString();
    }
 
    internal static string FormatNumber(double value) => value.ToString("0.####", CultureInfo.InvariantCulture);
}
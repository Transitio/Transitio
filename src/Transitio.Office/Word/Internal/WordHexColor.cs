namespace Transitio.Office;
 
// w:color's w:val attribute (ST_HexColor) only accepts a bare 6-digit hex value or "auto" - a
// leading '#' (the near-universal CSS convention for writing colors) doesn't match that pattern
// and would silently produce an invalid document. Strip a leading '#' if present and validate
// the result, rather than letting a very likely caller mistake through to the XML untouched.
internal static class WordHexColor
{
    internal static string Normalize(string hexRgb)
    {
        var value = hexRgb.StartsWith('#') ? hexRgb[1..] : hexRgb;
        if (value.Length != 6 || !value.All(Uri.IsHexDigit))
            throw new ArgumentException($"'{hexRgb}' is not a valid 6-digit hex RGB color (e.g. \"FF0000\").", nameof(hexRgb));
        return value;
    }
}
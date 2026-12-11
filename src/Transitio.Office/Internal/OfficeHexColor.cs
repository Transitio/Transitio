namespace Transitio.Office;
 
// Shared by Word (w:color's w:val, ST_HexColor) and Excel (a color's rgb attribute): both only
// accept bare hex digits, and a leading '#' (the near-universal CSS convention for writing
// colors) doesn't match that pattern and would silently produce an invalid document. Strip a
// leading '#' if present and validate the result, rather than letting a very likely caller
// mistake through to the XML untouched.
internal static class OfficeHexColor
{
    internal static string Normalize(string hexRgb)
    {
        var value = hexRgb.StartsWith('#') ? hexRgb[1..] : hexRgb;
        if (value.Length != 6 || !value.All(Uri.IsHexDigit))
            throw new ArgumentException($"'{hexRgb}' is not a valid 6-digit hex RGB color (e.g. \"FF0000\").", nameof(hexRgb));
        return value;
    }
}
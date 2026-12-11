namespace Transitio.Office;
 
// Validates and normalizes a hyperlink target for both Word and PDF. Only web and mail links are
// accepted: anything else (notably "javascript:" or "file:") is a classic way to smuggle
// something nasty into a document someone else will open, and no legitimate caller of a
// document generator needs it.
internal static class OfficeLinkTarget
{
    private static readonly string[] AllowedSchemes = { Uri.UriSchemeHttp, Uri.UriSchemeHttps, Uri.UriSchemeMailto };
 
    // Returns the absolute, percent-encoded form of the URL. That form is pure ASCII, which PDF's
    // literal strings require (EscapeLiteralString would otherwise turn non-Latin-1 characters
    // into '?'), and it is what Word expects for a relationship target.
    internal static string Normalize(string url, string parameterName)
    {
        if (url == null)
            throw new ArgumentNullException(parameterName);
        if (string.IsNullOrWhiteSpace(url))
            throw new ArgumentException("A link URL must not be empty.", parameterName);
 
        if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri))
            throw new ArgumentException($"'{url}' is not an absolute URL (e.g. \"https://example.com\").", parameterName);
 
        if (!AllowedSchemes.Contains(uri.Scheme, StringComparer.OrdinalIgnoreCase))
            throw new ArgumentException(
                $"'{uri.Scheme}:' links are not supported - use http, https, or mailto.", parameterName);
 
        return uri.AbsoluteUri;
    }
}
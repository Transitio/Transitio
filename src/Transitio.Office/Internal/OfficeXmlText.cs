using System.Text;
using System.Xml.Linq;
 
namespace Transitio.Office;
 
// XML 1.0 can't represent most control characters, the non-characters U+FFFE/U+FFFF, or a
// surrogate that isn't part of a pair, and XmlWriter refuses to write them. Real-world text
// (database fields, copy/paste, strings truncated mid-emoji) has all of those, so rather than let
// Build() throw a cryptic ArgumentException far from the offending call, they're replaced - the
// same trade the PDF writer makes for characters outside Latin-1.
internal static class OfficeXmlText
{
    // Control characters become a space (so adjacent words don't glue together); the others
    // become U+FFFD, the Unicode replacement character.
    internal static string Sanitize(string value)
    {
        StringBuilder? sanitized = null;
 
        for (var i = 0; i < value.Length; i++)
        {
            var c = value[i];
 
            if (char.IsHighSurrogate(c) && i + 1 < value.Length && char.IsLowSurrogate(value[i + 1]))
            {
                // A well-formed surrogate pair (an emoji, say) is legal - keep both halves.
                sanitized?.Append(c).Append(value[i + 1]);
                i++;
                continue;
            }
 
            char? replacement = null;
            if (c < ' ' && c != '\t' && c != '\n' && c != '\r')
                replacement = ' ';
            else if (c is '\uFFFE' or '\uFFFF' || char.IsSurrogate(c))
                replacement = '\uFFFD';
 
            if (replacement is { } r)
            {
                // Only allocate once something actually needs replacing.
                sanitized ??= new StringBuilder(value, 0, i, value.Length);
                sanitized.Append(r);
            }
            else
            {
                sanitized?.Append(c);
            }
        }
 
        return sanitized?.ToString() ?? value;
    }
 
    // Applies Sanitize to every text node and attribute value in the document, in place.
    internal static void Sanitize(XDocument document)
    {
        foreach (var element in document.Descendants())
        {
            foreach (var text in element.Nodes().OfType<XText>())
            {
                var clean = Sanitize(text.Value);
                if (!ReferenceEquals(clean, text.Value))
                    text.Value = clean;
            }
 
            foreach (var attribute in element.Attributes())
            {
                var clean = Sanitize(attribute.Value);
                if (!ReferenceEquals(clean, attribute.Value))
                    attribute.Value = clean;
            }
        }
    }
}
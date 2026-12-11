using System.Xml.Linq;
 
namespace Transitio.Office;
 
// word/header1.xml (w:hdr) and word/footer1.xml (w:ftr): each is just a single paragraph here.
internal static class WordHeaderFooterXmlFactory
{
    internal static XDocument CreateHeader(WordParagraphBlock paragraph) => Create("hdr", paragraph);
 
    internal static XDocument CreateFooter(WordParagraphBlock paragraph) => Create("ftr", paragraph);
 
    private static XDocument Create(string rootName, WordParagraphBlock paragraph)
    {
        var w = WordXmlNamespaces.W;
        var root = new XElement(w + rootName,
            new XAttribute(XNamespace.Xmlns + "w", w.NamespaceName),
            WordMlElementFactory.BuildParagraph(paragraph, relationships: null));
 
        return new XDocument(new XDeclaration("1.0", "UTF-8", "yes"), root);
    }
}
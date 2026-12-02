using System.Xml.Linq;
 
namespace Transitio.Office;
 
internal static class WordDocumentXmlFactory
{
    internal static XDocument Create(IReadOnlyList<IWordBlock> blocks, WordPageSize pageSize,
        IReadOnlyDictionary<byte[], int> imageRelationshipIds)
    {
        var w = WordXmlNamespaces.W;
        var body = new XElement(w + "body");
        var imageOccurrence = 0;
 
        foreach (var block in blocks)
        {
            body.Add(block switch
            {
                WordParagraphBlock paragraph => WordMlElementFactory.BuildParagraph(paragraph),
                WordTableBlock table => WordMlElementFactory.BuildTable(table),
                WordImageBlock image => WordMlElementFactory.BuildImageParagraph(
                    image, imageRelationshipIds[image.Bytes], ++imageOccurrence),
                _ => throw new InvalidOperationException($"Unhandled block type '{block.GetType()}'."),
            });
        }
 
        body.Add(WordMlElementFactory.BuildSectPr(pageSize));
 
        var document = new XElement(w + "document",
            new XAttribute(XNamespace.Xmlns + "w", w.NamespaceName),
            new XAttribute(XNamespace.Xmlns + "wp", WordXmlNamespaces.Wp.NamespaceName),
            new XAttribute(XNamespace.Xmlns + "a", WordXmlNamespaces.A.NamespaceName),
            new XAttribute(XNamespace.Xmlns + "pic", WordXmlNamespaces.Pic.NamespaceName),
            new XAttribute(XNamespace.Xmlns + "r", WordXmlNamespaces.R.NamespaceName),
            body);
 
        return new XDocument(new XDeclaration("1.0", "UTF-8", "yes"), document);
    }
}
using System.Xml.Linq;
 
namespace Transitio.Office;
 
internal static class WordPackageParts
{
    internal static XDocument CreateContentTypes()
    {
        var ct = WordXmlNamespaces.ContentTypes;
 
        var types = new XElement(ct + "Types",
            new XElement(ct + "Default",
                new XAttribute("Extension", "rels"),
                new XAttribute("ContentType", "application/vnd.openxmlformats-package.relationships+xml")),
            new XElement(ct + "Default",
                new XAttribute("Extension", "xml"),
                new XAttribute("ContentType", "application/xml")),
            new XElement(ct + "Default",
                new XAttribute("Extension", "png"),
                new XAttribute("ContentType", "image/png")),
            new XElement(ct + "Default",
                new XAttribute("Extension", "jpeg"),
                new XAttribute("ContentType", "image/jpeg")),
            new XElement(ct + "Override",
                new XAttribute("PartName", "/word/document.xml"),
                new XAttribute("ContentType", "application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml")),
            new XElement(ct + "Override",
                new XAttribute("PartName", "/docProps/core.xml"),
                new XAttribute("ContentType", "application/vnd.openxmlformats-package.core-properties+xml")),
            new XElement(ct + "Override",
                new XAttribute("PartName", "/docProps/app.xml"),
                new XAttribute("ContentType", "application/vnd.openxmlformats-officedocument.extended-properties+xml")));
 
        return new XDocument(new XDeclaration("1.0", "UTF-8", "yes"), types);
    }
 
    internal static XDocument CreateRootRelationships()
    {
        var rel = WordXmlNamespaces.PackageRelationships;
 
        var relationships = new XElement(rel + "Relationships",
            new XElement(rel + "Relationship",
                new XAttribute("Id", "rId1"),
                new XAttribute("Type", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument"),
                new XAttribute("Target", "word/document.xml")),
            new XElement(rel + "Relationship",
                new XAttribute("Id", "rId2"),
                new XAttribute("Type", "http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties"),
                new XAttribute("Target", "docProps/core.xml")),
            new XElement(rel + "Relationship",
                new XAttribute("Id", "rId3"),
                new XAttribute("Type", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/extended-properties"),
                new XAttribute("Target", "docProps/app.xml")));
 
        return new XDocument(new XDeclaration("1.0", "UTF-8", "yes"), relationships);
    }
 
    internal static XDocument CreateDocumentRelationships(IReadOnlyList<WordImageBlock> distinctImages)
    {
        var rel = WordXmlNamespaces.PackageRelationships;
        var relationships = new XElement(rel + "Relationships");
 
        for (var i = 0; i < distinctImages.Count; i++)
        {
            var extension = distinctImages[i].Format == OfficeImageFormat.Png ? "png" : "jpeg";
            relationships.Add(new XElement(rel + "Relationship",
                new XAttribute("Id", $"rId{i + 1}"),
                new XAttribute("Type", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/image"),
                new XAttribute("Target", $"media/image{i + 1}.{extension}")));
        }
 
        return new XDocument(new XDeclaration("1.0", "UTF-8", "yes"), relationships);
    }
 
    internal static XDocument CreateCoreProperties(string? title, string? author, DateTime createdUtc)
    {
        var cp = WordXmlNamespaces.CorePropertiesCp;
        var dc = WordXmlNamespaces.DublinCoreDc;
        var dcterms = WordXmlNamespaces.DublinCoreTerms;
        var xsi = WordXmlNamespaces.XsiInstance;
 
        var createdValue = createdUtc.ToString("yyyy-MM-ddTHH:mm:ssZ", System.Globalization.CultureInfo.InvariantCulture);
 
        var root = new XElement(cp + "coreProperties",
            new XAttribute(XNamespace.Xmlns + "cp", cp.NamespaceName),
            new XAttribute(XNamespace.Xmlns + "dc", dc.NamespaceName),
            new XAttribute(XNamespace.Xmlns + "dcterms", dcterms.NamespaceName),
            new XAttribute(XNamespace.Xmlns + "xsi", xsi.NamespaceName));
 
        if (author != null)
        {
            root.Add(new XElement(dc + "creator", author));
            root.Add(new XElement(cp + "lastModifiedBy", author));
        }
        if (title != null)
            root.Add(new XElement(dc + "title", title));
 
        root.Add(new XElement(dcterms + "created", new XAttribute(xsi + "type", "dcterms:W3CDTF"), createdValue));
        root.Add(new XElement(dcterms + "modified", new XAttribute(xsi + "type", "dcterms:W3CDTF"), createdValue));
 
        return new XDocument(new XDeclaration("1.0", "UTF-8", "yes"), root);
    }
 
    internal static XDocument CreateAppProperties()
    {
        var ep = WordXmlNamespaces.ExtendedProperties;
        var properties = new XElement(ep + "Properties", new XElement(ep + "Application", "Transitio.Office"));
        return new XDocument(new XDeclaration("1.0", "UTF-8", "yes"), properties);
    }
}
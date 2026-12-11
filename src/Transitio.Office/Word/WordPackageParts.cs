using System.Xml.Linq;
 
namespace Transitio.Office;
 
internal static class WordPackageParts
{
    internal static XDocument CreateContentTypes(bool hasNumbering, bool hasHeader, bool hasFooter)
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
 
        if (hasNumbering)
            types.Add(PartOverride(ct, "/word/numbering.xml", "numbering"));
        if (hasHeader)
            types.Add(PartOverride(ct, "/word/header1.xml", "header"));
        if (hasFooter)
            types.Add(PartOverride(ct, "/word/footer1.xml", "footer"));
 
        return new XDocument(new XDeclaration("1.0", "UTF-8", "yes"), types);
    }
 
    private static XElement PartOverride(XNamespace ct, string partName, string partKind)
        => new(ct + "Override",
            new XAttribute("PartName", partName),
            new XAttribute("ContentType", $"application/vnd.openxmlformats-officedocument.wordprocessingml.{partKind}+xml"));
 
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
 
    internal static XDocument CreateDocumentRelationships(WordRelationshipSet relationshipSet)
    {
        var rel = WordXmlNamespaces.PackageRelationships;
        var relationships = new XElement(rel + "Relationships");
 
        foreach (var relationship in relationshipSet.Relationships)
        {
            var element = new XElement(rel + "Relationship",
                new XAttribute("Id", relationship.Id),
                new XAttribute("Type", relationship.Type),
                new XAttribute("Target", relationship.Target));
 
            // A hyperlink target is a URL, not a part inside the package.
            if (relationship.IsExternal)
                element.Add(new XAttribute("TargetMode", "External"));
 
            relationships.Add(element);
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
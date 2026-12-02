using System.Xml.Linq;
 
namespace Transitio.Office;
 
internal static class ExcelRootRelationshipsXmlFactory
{
    internal static XDocument Create()
    {
        var rel = ExcelXmlNamespaces.PackageRelationships;
 
        var relationships = new XElement(rel + "Relationships",
            new XElement(rel + "Relationship",
                new XAttribute("Id", "rId1"),
                new XAttribute("Type", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument"),
                new XAttribute("Target", "xl/workbook.xml")));
 
        return new XDocument(new XDeclaration("1.0", "UTF-8", "yes"), relationships);
    }
}
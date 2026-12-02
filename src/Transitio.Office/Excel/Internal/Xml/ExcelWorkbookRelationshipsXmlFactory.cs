using System.Globalization;
using System.Xml.Linq;
 
namespace Transitio.Office;
 
internal static class ExcelWorkbookRelationshipsXmlFactory
{
    internal static XDocument Create(int sheetCount)
    {
        var rel = ExcelXmlNamespaces.PackageRelationships;
 
        var relationships = new XElement(rel + "Relationships");
        for (var i = 1; i <= sheetCount; i++)
        {
            var id = i.ToString(CultureInfo.InvariantCulture);
            relationships.Add(new XElement(rel + "Relationship",
                new XAttribute("Id", $"rId{id}"),
                new XAttribute("Type", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet"),
                new XAttribute("Target", $"worksheets/sheet{id}.xml")));
        }
 
        return new XDocument(new XDeclaration("1.0", "UTF-8", "yes"), relationships);
    }
}
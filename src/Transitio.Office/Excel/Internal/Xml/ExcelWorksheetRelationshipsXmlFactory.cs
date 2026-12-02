using System.Globalization;
using System.Xml.Linq;
 
namespace Transitio.Office;
 
// xl/worksheets/_rels/sheetN.xml.rels - only written for a sheet that has at least one image,
// pointing the worksheet at its drawing part.
internal static class ExcelWorksheetRelationshipsXmlFactory
{
    internal static XDocument Create(int sheetIndex)
    {
        var rel = ExcelXmlNamespaces.PackageRelationships;
        var sheetNumber = sheetIndex.ToString(CultureInfo.InvariantCulture);
 
        var relationships = new XElement(rel + "Relationships",
            new XElement(rel + "Relationship",
                new XAttribute("Id", "rId1"),
                new XAttribute("Type", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/drawing"),
                new XAttribute("Target", $"../drawings/drawing{sheetNumber}.xml")));
 
        return new XDocument(new XDeclaration("1.0", "UTF-8", "yes"), relationships);
    }
}
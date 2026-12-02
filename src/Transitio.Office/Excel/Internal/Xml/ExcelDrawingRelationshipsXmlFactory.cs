using System.Globalization;
using System.Xml.Linq;
 
namespace Transitio.Office;
 
internal static class ExcelDrawingRelationshipsXmlFactory
{
    internal static XDocument Create(IReadOnlyList<ExcelImage> images, IReadOnlyDictionary<byte[], int> globalImageIndexes)
    {
        var rel = ExcelXmlNamespaces.PackageRelationships;
        var relationships = new XElement(rel + "Relationships");
 
        for (var i = 0; i < images.Count; i++)
        {
            var localId = (i + 1).ToString(CultureInfo.InvariantCulture);
            var globalIndex = globalImageIndexes[images[i].Bytes];
            var extension = images[i].Format == OfficeImageFormat.Png ? "png" : "jpeg";
 
            relationships.Add(new XElement(rel + "Relationship",
                new XAttribute("Id", $"rId{localId}"),
                new XAttribute("Type", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/image"),
                new XAttribute("Target", $"../media/image{globalIndex}.{extension}")));
        }
 
        return new XDocument(new XDeclaration("1.0", "UTF-8", "yes"), relationships);
    }
}
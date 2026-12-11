using System.Globalization;
using System.Xml.Linq;
 
namespace Transitio.Office;
 
internal static class ExcelContentTypesXmlFactory
{
    internal static XDocument Create(int sheetCount, IReadOnlyList<int> sheetIndexesWithDrawings)
    {
        var ct = ExcelXmlNamespaces.ContentTypes;
 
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
                new XAttribute("PartName", "/xl/workbook.xml"),
                new XAttribute("ContentType", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml")),
            new XElement(ct + "Override",
                new XAttribute("PartName", "/xl/styles.xml"),
                new XAttribute("ContentType", "application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml")));
 
        for (var i = 1; i <= sheetCount; i++)
        {
            types.Add(new XElement(ct + "Override",
                new XAttribute("PartName", $"/xl/worksheets/sheet{i.ToString(CultureInfo.InvariantCulture)}.xml"),
                new XAttribute("ContentType", "application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml")));
        }
 
        foreach (var sheetIndex in sheetIndexesWithDrawings)
        {
            types.Add(new XElement(ct + "Override",
                new XAttribute("PartName", $"/xl/drawings/drawing{sheetIndex.ToString(CultureInfo.InvariantCulture)}.xml"),
                new XAttribute("ContentType", "application/vnd.openxmlformats-officedocument.drawing+xml")));
        }
 
        return new XDocument(new XDeclaration("1.0", "UTF-8", "yes"), types);
    }
}
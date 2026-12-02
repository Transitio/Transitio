using System.Globalization;
using System.Xml.Linq;
 
namespace Transitio.Office;
 
internal static class ExcelWorkbookXmlFactory
{
    internal static XDocument Create(IReadOnlyList<string> sheetNames)
    {
        var main = ExcelXmlNamespaces.Main;
        var r = ExcelXmlNamespaces.Relationships;
 
        var sheets = new XElement(main + "sheets");
        for (var i = 0; i < sheetNames.Count; i++)
        {
            var sheetNumber = (i + 1).ToString(CultureInfo.InvariantCulture);
            sheets.Add(new XElement(main + "sheet",
                new XAttribute("name", sheetNames[i]),
                new XAttribute("sheetId", sheetNumber),
                new XAttribute(r + "id", $"rId{sheetNumber}")));
        }
 
        var workbook = new XElement(main + "workbook",
            new XAttribute(XNamespace.Xmlns + "r", r.NamespaceName),
            sheets);
 
        return new XDocument(new XDeclaration("1.0", "UTF-8", "yes"), workbook);
    }
}
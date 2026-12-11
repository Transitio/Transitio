using System.Globalization;
using System.Xml.Linq;
 
namespace Transitio.Office;
 
internal static class ExcelWorkbookXmlFactory
{
    // CT_Workbook children are ordered: bookViews, sheets, calcPr. bookViews is what each
    // sheetView's workbookViewId="0" refers to, so it's always present.
    internal static XDocument Create(IReadOnlyList<string> sheetNames, bool hasFormulas)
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
            new XElement(main + "bookViews", new XElement(main + "workbookView")),
            sheets);
 
        // Formulas are stored without a cached result, so ask Excel to calculate on open.
        if (hasFormulas)
            workbook.Add(new XElement(main + "calcPr", new XAttribute("fullCalcOnLoad", "1")));
 
        return new XDocument(new XDeclaration("1.0", "UTF-8", "yes"), workbook);
    }
}
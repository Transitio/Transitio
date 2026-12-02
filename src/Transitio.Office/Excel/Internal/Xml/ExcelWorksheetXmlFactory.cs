using System.Globalization;
using System.Xml.Linq;
 
namespace Transitio.Office;
 
internal static class ExcelWorksheetXmlFactory
{
    // `cells` must already be sorted by row then column - ExcelSheetBuilder guarantees this
    // via the SortedDictionary it stores them in, since SpreadsheetML requires ascending
    // row/column order.
    internal static XDocument Create(IReadOnlyDictionary<(int Row, int Column), ExcelCellValue> cells, bool hasDrawing)
    {
        var main = ExcelXmlNamespaces.Main;
        var sheetData = new XElement(main + "sheetData");
 
        var rowsInOrder = cells.Keys.Select(k => k.Row).Distinct();
        foreach (var rowNumber in rowsInOrder)
        {
            var rowElement = new XElement(main + "row",
                new XAttribute("r", rowNumber.ToString(CultureInfo.InvariantCulture)));
 
            foreach (var ((row, column), value) in cells)
            {
                if (row != rowNumber)
                    continue;
 
                rowElement.Add(CreateCellElement(main, row, column, value));
            }
 
            sheetData.Add(rowElement);
        }
 
        var worksheet = new XElement(main + "worksheet",
            new XAttribute(XNamespace.Xmlns + "r", ExcelXmlNamespaces.Relationships.NamespaceName),
            sheetData);
 
        // <drawing> is valid as the last child of <worksheet> per CT_Worksheet's schema, since
        // every element between sheetData and drawing is optional and otherwise unemitted here.
        if (hasDrawing)
            worksheet.Add(new XElement(main + "drawing", new XAttribute(ExcelXmlNamespaces.Relationships + "id", "rId1")));
 
        return new XDocument(new XDeclaration("1.0", "UTF-8", "yes"), worksheet);
    }
 
    private static XElement CreateCellElement(XNamespace main, int row, int column, ExcelCellValue value)
    {
        var reference = ExcelCellReference.ToCellReference(row, column);
 
        return value.Kind switch
        {
            ExcelCellKind.InlineString => new XElement(main + "c",
                new XAttribute("r", reference),
                new XAttribute("t", "inlineStr"),
                new XElement(main + "is",
                    new XElement(main + "t",
                        new XAttribute(XNamespace.Xml + "space", "preserve"),
                        value.StringValue))),
 
            ExcelCellKind.Boolean => new XElement(main + "c",
                new XAttribute("r", reference),
                new XAttribute("t", "b"),
                new XElement(main + "v", value.BoolValue ? "1" : "0")),
 
            ExcelCellKind.Number => new XElement(main + "c",
                new XAttribute("r", reference),
                new XElement(main + "v", value.NumberValue.ToString(CultureInfo.InvariantCulture))),
 
            _ => throw new InvalidOperationException($"Unhandled cell kind '{value.Kind}'."),
        };
    }
}
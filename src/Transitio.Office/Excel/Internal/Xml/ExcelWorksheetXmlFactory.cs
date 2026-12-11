using System.Globalization;
using System.Xml.Linq;
 
namespace Transitio.Office;
 
internal static class ExcelWorksheetXmlFactory
{
    // Excel's width unit is the width of a digit in the default font (7px for Calibri 11) plus
    // 5px of padding, truncated to 1/256ths - the formula from ECMA-376 18.3.1.13. Users give
    // "characters", so convert to the stored value.
    private const double MaxDigitWidthPixels = 7;
    private const double PaddingPixels = 5;
 
    // CT_Worksheet requires its children in this order (only those used here):
    // sheetViews, cols, sheetData, mergeCells, drawing.
    internal static XDocument Create(ExcelSheetBuilder sheet, Func<ExcelStyleSpec, int> styleIndexOf, bool hasDrawing)
    {
        var main = ExcelXmlNamespaces.Main;
 
        var worksheet = new XElement(main + "worksheet",
            new XAttribute(XNamespace.Xmlns + "r", ExcelXmlNamespaces.Relationships.NamespaceName));
 
        var sheetViews = CreateSheetViews(main, sheet.FrozenRows, sheet.FrozenColumns);
        if (sheetViews != null)
            worksheet.Add(sheetViews);
 
        if (sheet.ColumnWidths.Count > 0)
            worksheet.Add(CreateColumns(main, sheet.ColumnWidths));
 
        worksheet.Add(CreateSheetData(main, sheet, styleIndexOf));
 
        if (sheet.MergedRanges.Count > 0)
        {
            var mergeCells = new XElement(main + "mergeCells",
                new XAttribute("count", sheet.MergedRanges.Count.ToString(CultureInfo.InvariantCulture)));
            foreach (var range in sheet.MergedRanges)
                mergeCells.Add(new XElement(main + "mergeCell", new XAttribute("ref", range.ToReference())));
            worksheet.Add(mergeCells);
        }
 
        // <drawing> is valid after mergeCells per CT_Worksheet's schema, since every element
        // between them is optional and otherwise unemitted here.
        if (hasDrawing)
            worksheet.Add(new XElement(main + "drawing", new XAttribute(ExcelXmlNamespaces.Relationships + "id", "rId1")));
 
        return new XDocument(new XDeclaration("1.0", "UTF-8", "yes"), worksheet);
    }
 
    private static XElement? CreateSheetViews(XNamespace main, int frozenRows, int frozenColumns)
    {
        if (frozenRows == 0 && frozenColumns == 0)
            return null;
 
        var topLeftCell = ExcelCellReference.ToCellReference(frozenRows + 1, frozenColumns + 1);
        var activePane = (frozenRows > 0, frozenColumns > 0) switch
        {
            (true, true) => "bottomRight",
            (true, false) => "bottomLeft",
            _ => "topRight",
        };
 
        var pane = new XElement(main + "pane");
        if (frozenColumns > 0)
            pane.Add(new XAttribute("xSplit", frozenColumns.ToString(CultureInfo.InvariantCulture)));
        if (frozenRows > 0)
            pane.Add(new XAttribute("ySplit", frozenRows.ToString(CultureInfo.InvariantCulture)));
        pane.Add(new XAttribute("topLeftCell", topLeftCell));
        pane.Add(new XAttribute("activePane", activePane));
        pane.Add(new XAttribute("state", "frozen"));
 
        return new XElement(main + "sheetViews",
            new XElement(main + "sheetView", new XAttribute("workbookViewId", "0"), pane));
    }
 
    private static XElement CreateColumns(XNamespace main, IReadOnlyDictionary<int, double> widths)
    {
        var cols = new XElement(main + "cols");
        foreach (var (column, widthInCharacters) in widths.OrderBy(w => w.Key))
        {
            var stored = Math.Truncate((widthInCharacters * MaxDigitWidthPixels + PaddingPixels) / MaxDigitWidthPixels * 256) / 256;
            var columnNumber = column.ToString(CultureInfo.InvariantCulture);
            cols.Add(new XElement(main + "col",
                new XAttribute("min", columnNumber),
                new XAttribute("max", columnNumber),
                new XAttribute("width", stored.ToString(CultureInfo.InvariantCulture)),
                new XAttribute("customWidth", "1")));
        }
        return cols;
    }
 
    private static XElement CreateSheetData(XNamespace main, ExcelSheetBuilder sheet, Func<ExcelStyleSpec, int> styleIndexOf)
    {
        // Valued cells, style-only cells and rows that only carry a custom height all need an
        // element, and SpreadsheetML requires rows and the cells within them in ascending order.
        var cellsByRow = sheet.Cells.Keys.Concat(sheet.Styles.Keys)
            .Distinct()
            .GroupBy(key => key.Row)
            .ToDictionary(group => group.Key, group => group.Select(key => key.Column).OrderBy(c => c).ToList());
 
        var rowNumbers = cellsByRow.Keys.Concat(sheet.RowHeights.Keys).Distinct().OrderBy(r => r);
 
        var sheetData = new XElement(main + "sheetData");
        foreach (var rowNumber in rowNumbers)
        {
            var rowElement = new XElement(main + "row",
                new XAttribute("r", rowNumber.ToString(CultureInfo.InvariantCulture)));
 
            if (sheet.RowHeights.TryGetValue(rowNumber, out var height))
            {
                rowElement.Add(new XAttribute("ht", height.ToString(CultureInfo.InvariantCulture)));
                rowElement.Add(new XAttribute("customHeight", "1"));
            }
 
            if (cellsByRow.TryGetValue(rowNumber, out var columns))
            {
                foreach (var column in columns)
                    rowElement.Add(CreateCellElement(main, rowNumber, column, sheet, styleIndexOf));
            }
 
            sheetData.Add(rowElement);
        }
        return sheetData;
    }
 
    private static XElement CreateCellElement(
        XNamespace main, int row, int column, ExcelSheetBuilder sheet, Func<ExcelStyleSpec, int> styleIndexOf)
    {
        var reference = ExcelCellReference.ToCellReference(row, column);
        var hasValue = sheet.Cells.TryGetValue((row, column), out var value);
 
        var spec = sheet.Styles.TryGetValue((row, column), out var style) ? style.ToSpec() : ExcelStyleSpec.Default;
        // A date shows as a serial number unless it has a date format, so a date cell gets the
        // default one - but an explicit number format the caller chose always wins.
        if (hasValue && value.Kind == ExcelCellKind.Date && spec.NumberFormat == null)
            spec = spec with { NumberFormat = ExcelStyleSpec.DefaultDateFormat };
 
        var styleIndex = styleIndexOf(spec);
        var cell = new XElement(main + "c", new XAttribute("r", reference));
        if (styleIndex != 0)
            cell.Add(new XAttribute("s", styleIndex.ToString(CultureInfo.InvariantCulture)));
 
        if (!hasValue)
            return cell;
 
        switch (value.Kind)
        {
            case ExcelCellKind.InlineString:
                cell.Add(new XAttribute("t", "inlineStr"));
                cell.Add(new XElement(main + "is",
                    new XElement(main + "t",
                        new XAttribute(XNamespace.Xml + "space", "preserve"),
                        value.StringValue)));
                break;
 
            case ExcelCellKind.Boolean:
                cell.Add(new XAttribute("t", "b"));
                cell.Add(new XElement(main + "v", value.BoolValue ? "1" : "0"));
                break;
 
            case ExcelCellKind.Number:
            case ExcelCellKind.Date:
                cell.Add(new XElement(main + "v", value.NumberValue.ToString(CultureInfo.InvariantCulture)));
                break;
 
            case ExcelCellKind.Formula:
                cell.Add(new XElement(main + "f", value.StringValue));
                break;
 
            default:
                throw new InvalidOperationException($"Unhandled cell kind '{value.Kind}'.");
        }
 
        return cell;
    }
}
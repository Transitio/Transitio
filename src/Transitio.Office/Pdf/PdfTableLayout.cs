namespace Transitio.Office;
 
internal sealed record PdfMeasuredRow(IReadOnlyList<IReadOnlyList<string>> CellLines, double Height);
 
// Shared by PdfPageBuilder.AddTable (when AutoRowHeight is on) and the flow builder's tables:
// wraps every cell to its column, sizes each row to its tallest cell, and draws the result.
internal static class PdfTableLayout
{
    internal static List<PdfMeasuredRow> Measure(
        IReadOnlyList<double> columnWidths, IReadOnlyList<IReadOnlyList<string>> rows,
        PdfTextStyle textStyle, double padding, double minimumRowHeight)
    {
        var lineHeight = textStyle.FontSize * textStyle.LineHeight;
        var measured = new List<PdfMeasuredRow>(rows.Count);
 
        foreach (var row in rows)
        {
            var cellLines = new List<IReadOnlyList<string>>(row.Count);
            var maxLines = 0;
            for (var column = 0; column < row.Count; column++)
            {
                var available = Math.Max(0, columnWidths[column] - 2 * padding);
                var lines = TextLayout.Wrap(row[column], textStyle.Font, textStyle.FontSize, available);
                cellLines.Add(lines);
                maxLines = Math.Max(maxLines, lines.Count);
            }
 
            measured.Add(new PdfMeasuredRow(cellLines, Math.Max(minimumRowHeight, maxLines * lineHeight + 2 * padding)));
        }
 
        return measured;
    }
 
    // Draws rows top-down from topY and returns the Y of the table's bottom edge. Text is placed
    // from the top of each cell, one wrapped line after another.
    internal static double Draw(
        PdfPage page, double x, double topY, IReadOnlyList<double> columnWidths,
        IReadOnlyList<PdfMeasuredRow> rows, PdfTextStyle textStyle, PdfShapeStyle border, double padding)
    {
        var totalHeight = rows.Sum(row => row.Height);
        var totalWidth = columnWidths.Sum();
        var bottom = topY - totalHeight;
 
        page.Ops.Add(new PdfRectOp(x, bottom, totalWidth, totalHeight, border));
 
        var separatorY = topY;
        for (var r = 0; r < rows.Count - 1; r++)
        {
            separatorY -= rows[r].Height;
            page.Ops.Add(new PdfLineOp(x, separatorY, x + totalWidth, separatorY, border));
        }
 
        var columnX = x;
        for (var c = 0; c < columnWidths.Count - 1; c++)
        {
            columnX += columnWidths[c];
            page.Ops.Add(new PdfLineOp(columnX, bottom, columnX, topY, border));
        }
 
        var lineHeight = textStyle.FontSize * textStyle.LineHeight;
        var cellTopY = topY;
        foreach (var row in rows)
        {
            var cellX = x;
            for (var c = 0; c < row.CellLines.Count; c++)
            {
                for (var line = 0; line < row.CellLines[c].Count; line++)
                {
                    if (row.CellLines[c][line].Length == 0)
                        continue; // blank line inside a cell: space only
 
                    var baseline = cellTopY - padding - textStyle.FontSize - line * lineHeight;
                    page.Ops.Add(new PdfTextOp(row.CellLines[c][line], cellX + padding, baseline,
                        textStyle.Font, textStyle.FontSize, textStyle.Color));
                }
                cellX += columnWidths[c];
            }
            cellTopY -= row.Height;
        }
 
        return bottom;
    }
}
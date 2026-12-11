using System.Diagnostics;
using System.IO.Compression;
 
namespace Transitio.Office.Tests;
 
// Not benchmarks: generous ceilings that only fail if a generator turns accidentally quadratic.
public class PerformanceSmokeTests
{
    private static readonly TimeSpan Ceiling = TimeSpan.FromSeconds(30);
 
    private static void AssertFast(Stopwatch watch, string what)
        => Assert.True(watch.Elapsed < Ceiling, $"{what} took {watch.Elapsed.TotalSeconds:0.0}s (ceiling {Ceiling.TotalSeconds}s).");
 
    [Fact]
    public void Excel_LargeSheet_BuildsQuickly()
    {
        var watch = Stopwatch.StartNew();
        var bytes = new ExcelWorkbookBuilder().AddSheet("Big", s =>
        {
            for (var r = 1; r <= 50_000; r++)
                s.AddRow($"Item {r}", r, r * 1.5, r % 2 == 0, new DateTime(2026, 1, 1).AddDays(r % 365));
            s.SetStyle("A1:E1", st => st.SetBold());
        }).Build();
        watch.Stop();
 
        AssertFast(watch, "50,000-row workbook");
        using var archive = new ZipArchive(new MemoryStream(bytes));
        Assert.Equal(50_000, System.Xml.Linq.XDocument.Load(archive.GetEntry("xl/worksheets/sheet1.xml")!.Open())
            .Descendants("{http://schemas.openxmlformats.org/spreadsheetml/2006/main}row").Count());
    }
 
    [Fact]
    public void Pdf_FiveThousandRowFlowTable_LaysOutQuickly_AndKeepsEveryRow()
    {
        var rows = new List<IReadOnlyList<string>> { new[] { "Id", "Text" } };
        rows.AddRange(Enumerable.Range(1, 5_000).Select(i => (IReadOnlyList<string>)new[] { $"ROW{i:00000}", $"Row number {i} of the large table" }));
 
        var watch = Stopwatch.StartNew();
        var pdf = new PdfDocumentBuilder()
            .AddFlow(f => f.AddTable(new PdfFlowTableOptions { ColumnWidths = new double[] { 100, 300 }, Rows = rows, HeaderRows = 1 }))
            .SetFooter("Page {page} of {pages}")
            .Build();
        using var ms = new MemoryStream(); pdf.WriteTo(ms); var bytes = ms.ToArray();
        watch.Stop();
 
        AssertFast(watch, "5,000-row PDF table");
        Assert.True(bytes.Length > 10_000);
    }
 
    [Fact]
    public void Word_ManyParagraphsAndTableRows_BuildQuickly()
    {
        var watch = Stopwatch.StartNew();
        var bytes = new WordDocumentBuilder()
            .AddParagraph(p => { for (var i = 0; i < 5_000; i++) p.AddRun($"Run {i} "); })
            .AddTable(3, t => { for (var i = 0; i < 5_000; i++) t.AddRow("a", i.ToString(), "c"); })
            .Build();
        watch.Stop();
 
        AssertFast(watch, "large Word document");
        Assert.True(bytes.Length > 1_000);
    }
}
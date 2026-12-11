using System.Globalization;
using System.IO.Compression;
using System.Text.RegularExpressions;
 
namespace Transitio.Office.Tests;
 
// File formats are culture-neutral: a decimal comma, a different minus sign (sv-SE uses U+2212),
// a Hijri/Buddhist calendar or a Turkish dotless-i must never leak into the output. The same
// document built under any culture has to be identical to the one built under the invariant culture.
public class CultureInvarianceTests
{
    public static IEnumerable<object[]> Cultures => new[] { "de-DE", "fr-FR", "tr-TR", "sv-SE", "ar-SA", "th-TH", "fa-IR" }
        .Select(name => new object[] { name });
 
    [Theory]
    [MemberData(nameof(Cultures))]
    public void Pdf_IsIdenticalUnderAnyCulture(string cultureName)
        => AssertIdenticalUnderCulture(cultureName, BuildPdf, (a, b) => Assert.Equal(a, b));
 
    [Theory]
    [MemberData(nameof(Cultures))]
    public void Word_IsIdenticalUnderAnyCulture(string cultureName)
        => AssertIdenticalUnderCulture(cultureName, BuildWord, AssertSamePackageParts);
 
    [Theory]
    [MemberData(nameof(Cultures))]
    public void Excel_IsIdenticalUnderAnyCulture(string cultureName)
        => AssertIdenticalUnderCulture(cultureName, BuildExcel, AssertSamePackageParts);
 
    [Theory]
    [MemberData(nameof(Cultures))]
    public void WordCoreProperties_TimestampIsAlwaysInvariantIso8601(string cultureName)
    {
        // The created/modified time differs on every build, so it can't be compared byte-for-byte -
        // check its shape instead: a Hijri or Thai-Buddhist calendar would produce a different year.
        using var scope = new CultureScope(cultureName);
        if (!scope.Available)
            return;
 
        var bytes = new WordDocumentBuilder().SetTitle("t").Build();
        using var archive = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        using var reader = new StreamReader(archive.GetEntry("docProps/core.xml")!.Open());
        var core = reader.ReadToEnd();
 
        var created = Regex.Match(core, @"<dcterms:created[^>]*>([^<]*)</dcterms:created>").Groups[1].Value;
        Assert.Matches(@"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}Z$", created);
        Assert.InRange(int.Parse(created[..4], CultureInfo.InvariantCulture), DateTime.UtcNow.Year - 1, DateTime.UtcNow.Year + 1);
    }
 
    // --- documents with everything that formats a number or date ----------------------------
 
    private static byte[] BuildPdf()
    {
        var png = TestImages.CreatePng(10, 7, withAlpha: true);
        var builder = new PdfDocumentBuilder()
            .AddPage(p =>
            {
                p.AddText("negative", -5.5, 700.25, new PdfTextStyle { FontSize = 10.5, Color = PdfColor.FromRgb(10, 20, 30) });
                p.AddParagraph("a fractional flow of text that wraps over several lines in a narrow column", 72.5, 600.75, 120.5);
                p.AddRectangle(10.5, 10.25, 100.75, 50.125, new PdfShapeStyle { LineWidth = 0.75, FillColor = PdfColor.FromRgb(200, 100, 50) });
                p.AddLine(0.5, 0.5, 99.5, 99.5);
                p.AddLink("link", 100.5, 400.5, "https://example.com/?a=1.5&b=-2");
                p.AddImage(png, 300.5, 300.25, 33.3, 22.2);
                p.AddTable(new PdfTableOptions
                {
                    X = 72.5, Y = 500.5, AutoRowHeight = true,
                    ColumnWidths = new[] { 80.5, 90.25 },
                    Rows = new[] { new[] { "cell one is long enough to wrap", "b" } },
                });
            })
            .AddFlow(PdfPageSize.A4, new PdfMargins(50.5, 60.25, 50.5, 60.25), f => f
                .AddParagraph("flowed text " + string.Join(" ", Enumerable.Repeat("word", 80)), new PdfTextStyle { FontSize = 10.5, LineHeight = 1.35 })
                .AddSpacing(12.5)
                .AddImage(png, 100.5, 70.25))
            .SetHeader("Header {page}/{pages}", alignment: PdfTextAlignment.Right)
            .SetFooter("Footer {page}", alignment: PdfTextAlignment.Center);
 
        using var stream = new MemoryStream();
        builder.Save(stream);
        return stream.ToArray();
    }
 
    private static byte[] BuildWord()
        => new WordDocumentBuilder()
            .SetTitle("Title").SetAuthor("Author")
            .SetHeader("h", o => o.SetFontSize(11))
            .SetFooter(f => f.AddPageNumber().AddRun(" / ").AddPageCount())
            .AddParagraph("text", o => o.SetFontSize(13).SetSpacingBefore(7).SetSpacingAfter(9).SetFontColor("#aBcDeF"))
            .AddBulletedList("one", "two").AddNumberedList("a", "b")
            .AddParagraph(p => p.AddHyperlink("link", "https://example.com/café?x=1.5"))
            .AddImage(TestImages.CreatePng(20, 13, withAlpha: false), 55.5, 33.3)
            .AddTable(2, t => t.AddRow("1", "2").SetColumnWidths(100, 200).SetBorderWidth(2))
            .Build();
 
    private static byte[] BuildExcel()
        => new ExcelWorkbookBuilder()
            .AddSheet("Sheet1", s => s
                .SetCell(1, 1, -1.5)
                .SetCell(2, 1, 1234567.891)
                .SetCell(3, 1, 0.000012345)
                .SetCell(4, 1, 1e21)
                .AddRow(1.25m, 7L, 3.5f, new DateTime(2026, 12, 31, 13, 45, 59))
                .SetCell(6, 1, new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.FromHours(-7)))
                .SetFormula(7, 1, "SUM(A1:A2)*1.5")
                .SetStyle("A1:C2", st => st.SetBold().SetItalic().SetFontSize(10.5).SetFontColor("#aabbcc").SetFill("ddeeff").SetBorders().SetNumberFormat("0.00;[Red]-0.00"))
                .SetColumnWidth(1, 18.5)
                .SetColumnWidth(2, 7.25)
                .SetRowHeight(1, 24.5)
                .MergeCells("E1:G2")
                .FreezePanes(2, 1)
                .AddImage(TestImages.CreatePng(9, 9, withAlpha: false), 9, 9, 40.5, 20.25))
            .Build();
 
    // --- plumbing ---------------------------------------------------------------------------
 
    private static void AssertIdenticalUnderCulture(string cultureName, Func<byte[]> build, Action<byte[], byte[]> assertSame)
    {
        using var scope = new CultureScope(cultureName);
        if (!scope.Available)
            return; // this machine has no data for the culture (e.g. invariant-globalization mode)
 
        byte[] invariant;
        using (new CultureScope(CultureInfo.InvariantCulture.Name))
            invariant = build();
 
        assertSame(invariant, build());
    }
 
    private static void AssertSamePackageParts(byte[] expected, byte[] actual)
    {
        var expectedParts = ReadParts(expected);
        var actualParts = ReadParts(actual);
 
        Assert.Equal(expectedParts.Keys.OrderBy(k => k), actualParts.Keys.OrderBy(k => k));
        foreach (var (name, content) in expectedParts)
            Assert.True(content.SequenceEqual(actualParts[name]), $"Part '{name}' differs between the invariant and the tested culture.");
    }
 
    // The core-properties part carries the build time, so it's excluded here and checked on its own.
    private static Dictionary<string, byte[]> ReadParts(byte[] package)
    {
        using var archive = new ZipArchive(new MemoryStream(package), ZipArchiveMode.Read);
        return archive.Entries
            .Where(e => e.FullName != "docProps/core.xml")
            .ToDictionary(e => e.FullName, e =>
            {
                using var stream = e.Open();
                using var memory = new MemoryStream();
                stream.CopyTo(memory);
                return memory.ToArray();
            });
    }
 
    private sealed class CultureScope : IDisposable
    {
        private readonly CultureInfo _previousCulture = CultureInfo.CurrentCulture;
        private readonly CultureInfo _previousUiCulture = CultureInfo.CurrentUICulture;
 
        internal CultureScope(string name)
        {
            try
            {
                var culture = CultureInfo.GetCultureInfo(name);
                CultureInfo.CurrentCulture = culture;
                CultureInfo.CurrentUICulture = culture;
                Available = true;
            }
            catch (CultureNotFoundException)
            {
                Available = false;
            }
        }
 
        internal bool Available { get; }
 
        public void Dispose()
        {
            CultureInfo.CurrentCulture = _previousCulture;
            CultureInfo.CurrentUICulture = _previousUiCulture;
        }
    }
}
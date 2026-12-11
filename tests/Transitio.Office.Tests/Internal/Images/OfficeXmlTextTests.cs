using System.IO.Compression;
using System.Xml.Linq;
 
namespace Transitio.Office.Tests;
 
// Text from databases, copy/paste and truncated strings routinely contains characters that are not
// legal in XML 1.0. XmlWriter refuses them, which would otherwise surface as a cryptic
// ArgumentException from Build() long after the offending call - so they're replaced instead.
public class OfficeXmlTextTests
{
    private static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    private static readonly XNamespace S = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
 
    [Theory]
    [InlineData("plain text", "plain text")]
    [InlineData("tab\tnewline\ncarriage\rreturn", "tab\tnewline\ncarriage\rreturn")] // the legal control characters stay
    [InlineData("a\u000Bb", "a b")]                  // vertical tab
    [InlineData("a\0b", "a b")]
    [InlineData("a\u001Fb", "a b")]
    [InlineData("smile 😀 ok", "smile 😀 ok")] // a valid surrogate pair (an emoji) is untouched
    [InlineData("café 中文", "café 中文")]
    public void Sanitize_ReplacesOnlyCharactersXmlCannotRepresent(string input, string expected)
        => Assert.Equal(expected, OfficeXmlText.Sanitize(input));
 
    [Theory]
    [InlineData(0xFFFE)]
    [InlineData(0xFFFF)]
    public void Sanitize_ReplacesTheNonCharacters(int codePoint)
    {
        // Passed as numbers: U+FFFE and U+FFFF written as string literals in an [InlineData] attribute
        // are rewritten to U+FFFD by the metadata encoding, which would make this test vacuous.
        var input = "a" + (char)codePoint + "b";
 
        Assert.Equal("a\uFFFDb", OfficeXmlText.Sanitize(input));
    }
 
    [Fact]
    public void Sanitize_ReplacesSurrogatesThatAreNotPartOfAPair()
    {
        // Built at runtime: a lone surrogate inside an [InlineData] attribute is corrupted by the
        // metadata encoding before the test ever sees it.
        var high = ((char)0xD800).ToString();
        var low = ((char)0xDC00).ToString();
 
        Assert.Equal("a�b", OfficeXmlText.Sanitize("a" + high + "b"));
        Assert.Equal("a�b", OfficeXmlText.Sanitize("a" + low + "b"));
        Assert.Equal("end�", OfficeXmlText.Sanitize("end" + high));            // truncated pair at the very end
        Assert.Equal("��", OfficeXmlText.Sanitize(low + high));           // reversed halves are not a pair
        Assert.Equal("😀�", OfficeXmlText.Sanitize("😀" + high)); // a good pair, then a stray half
    }
 
    [Fact]
    public void Sanitize_ReturnsTheSameStringInstanceWhenNothingNeedsReplacing()
    {
        var text = new string('x', 100) + "café";
        Assert.Same(text, OfficeXmlText.Sanitize(text)); // no allocation on the common path
    }
 
    [Fact]
    public void Word_TextWithIllegalXmlCharacters_BuildsInsteadOfThrowing()
    {
        var bytes = new WordDocumentBuilder()
            .SetTitle("Report\u000B2026")
            .AddParagraph("pasted\u000Btext \uD800 here")
            .AddBulletedList("item\0one")
            .AddTable(1, t => t.AddRow("cell\u0001"))
            .Build();
 
        var text = string.Concat(Load(bytes, "word/document.xml").Descendants(W + "t").Select(t => t.Value));
        Assert.Contains("pasted text � here", text);
        Assert.Contains("item one", text);
        Assert.Contains("cell ", text);
    }
 
    [Fact]
    public void Excel_TextWithIllegalXmlCharacters_BuildsInsteadOfThrowing()
    {
        var bytes = new ExcelWorkbookBuilder()
            .AddSheet("Sheet1", s => s
                .SetCell(1, 1, "from a database\u000B")
                .SetCell(2, 1, "broken \uDC00 pair")
                .SetFormula(3, 1, "CONCAT(\"a\u0001\",\"b\")"))
            .Build();
 
        var sheet = Load(bytes, "xl/worksheets/sheet1.xml");
        Assert.Equal(new[] { "from a database ", "broken � pair" }, sheet.Descendants(S + "t").Select(t => t.Value));
        Assert.Equal("CONCAT(\"a \",\"b\")", sheet.Descendants(S + "f").Single().Value);
    }
 
    [Fact]
    public void Hyperlink_AndAttributeValues_AreSanitizedToo()
    {
        // Attribute values go through the same XmlWriter checks as element text.
        var bytes = new ExcelWorkbookBuilder().AddSheet("Sheet1", s => s
            .SetCell(1, 1, "x")
            .SetStyle(1, 1, st => st.SetNumberFormat("0\u000B.00")))
            .Build();
 
        var format = Load(bytes, "xl/styles.xml").Descendants(S + "numFmt").Single();
        Assert.Equal("0 .00", format.Attribute("formatCode")!.Value);
    }
 
    private static XDocument Load(byte[] bytes, string entryName)
    {
        using var archive = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        using var stream = archive.GetEntry(entryName)!.Open();
        return XDocument.Load(stream);
    }
}
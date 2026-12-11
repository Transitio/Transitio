namespace Transitio.Office.Tests;
 
public class ExcelCellReferenceTests
{
    [Theory]
    [InlineData(1, "A")]
    [InlineData(26, "Z")]
    [InlineData(27, "AA")]
    [InlineData(702, "ZZ")]
    [InlineData(703, "AAA")]
    public void ToColumnLetters_Column_ReturnsExpectedLetters(int column, string expected)
        => Assert.Equal(expected, ExcelCellReference.ToColumnLetters(column));
 
    [Fact]
    public void ToColumnLetters_ColumnLessThanOne_ThrowsArgumentOutOfRangeException()
        => Assert.Throws<ArgumentOutOfRangeException>(() => ExcelCellReference.ToColumnLetters(0));
 
    [Theory]
    [InlineData(1, 1, "A1")]
    [InlineData(27, 27, "AA27")]
    [InlineData(702, 702, "ZZ702")]
    public void ToCellReference_RowAndColumn_ReturnsExpectedReference(int row, int column, string expected)
        => Assert.Equal(expected, ExcelCellReference.ToCellReference(row, column));
 
    [Theory]
    [InlineData("A1", 1, 1)]
    [InlineData("AA27", 27, 27)]
    [InlineData("ZZ702", 702, 702)]
    [InlineData("b2", 2, 2)]
    public void Parse_ValidReference_ReturnsRowAndColumn(string reference, int expectedRow, int expectedColumn)
    {
        var (row, column) = ExcelCellReference.Parse(reference);
        Assert.Equal(expectedRow, row);
        Assert.Equal(expectedColumn, column);
    }
 
    [Theory]
    [InlineData("")]
    [InlineData("1A")]
    [InlineData("A")]
    [InlineData("A0")]
    public void Parse_InvalidReference_Throws(string reference)
        => Assert.ThrowsAny<Exception>(() => ExcelCellReference.Parse(reference));
 
    [Fact]
    public void Parse_ColumnLettersFarBeyondExcelsLimit_ThrowsInsteadOfWrappingIntoAValidColumn()
    {
        // "QPUBDFTR" is a column number in the billions; accumulated in a 32-bit int it silently
        // wraps around to column 2386, which would address the wrong cell with no error.
        Assert.Throws<FormatException>(() => ExcelCellReference.Parse("QPUBDFTR1"));
        Assert.Throws<FormatException>(() => ExcelCellReference.ParseRange("A1:QPUBDFTR1"));
        Assert.Throws<FormatException>(() => ExcelCellReference.Parse(new string('Z', 40) + "1"));
    }
 
    [Fact]
    public void Parse_ColumnJustPastTheLimit_StillParses_SoCallersReportTheirOwnRangeError()
    {
        // XFE is column 16385 - one past the real maximum. Parse only guards against overflow;
        // the builders own the "out of Excel's range" error (ArgumentOutOfRangeException).
        Assert.Equal((1, 16385), ExcelCellReference.Parse("XFE1"));
    }
 
    [Theory]
    [InlineData("A1:C3", 1, 1, 3, 3)]
    [InlineData("C3:A1", 1, 1, 3, 3)]   // corners in any order are normalized
    [InlineData("C1:A3", 1, 1, 3, 3)]   // mixed corners too
    [InlineData("B2", 2, 2, 2, 2)]      // a lone cell is a one-cell range
    [InlineData("AA10:AB11", 10, 27, 11, 28)]
    public void ParseRange_NormalizesToTopLeftAndBottomRight(string range, int firstRow, int firstColumn, int lastRow, int lastColumn)
        => Assert.Equal(new ExcelCellRange(firstRow, firstColumn, lastRow, lastColumn), ExcelCellReference.ParseRange(range));
 
    [Theory]
    [InlineData("")]
    [InlineData("A1:B2:C3")]
    [InlineData("A1:")]
    [InlineData(":B2")]
    [InlineData("A1:0")]
    public void ParseRange_Invalid_Throws(string range)
        => Assert.ThrowsAny<Exception>(() => ExcelCellReference.ParseRange(range));
 
    [Theory]
    [InlineData("A1:C3", "C3:D4", true)]   // share a corner cell
    [InlineData("A1:C3", "B2:B2", true)]   // contained
    [InlineData("A1:C3", "D1:E3", false)]  // adjacent columns
    [InlineData("A1:C3", "A4:C5", false)]  // adjacent rows
    [InlineData("A1:C3", "D4:E5", false)]  // diagonal neighbours
    public void Overlaps_IsTrueExactlyWhenRangesShareACell(string a, string b, bool expected)
    {
        var first = ExcelCellReference.ParseRange(a);
        var second = ExcelCellReference.ParseRange(b);
        Assert.Equal(expected, first.Overlaps(second));
        Assert.Equal(expected, second.Overlaps(first));
    }
 
    [Fact]
    public void CellRange_CountAndReference()
    {
        var range = ExcelCellReference.ParseRange("A1:C2");
        Assert.Equal(6, range.CellCount);
        Assert.Equal("A1:C2", range.ToReference());
        Assert.Equal("B2", ExcelCellReference.ParseRange("B2").ToReference());
    }
}
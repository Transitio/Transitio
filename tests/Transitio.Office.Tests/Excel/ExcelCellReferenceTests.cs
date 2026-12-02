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
}
using System.Text;
using ScadaLattice.Application.Datasets;
using ScadaLattice.Domain.Datasets;
using ScadaLattice.Infrastructure.Datasets;

namespace ScadaLattice.DatasetTests.Reading;

public sealed class CsvDatasetRowReaderTests
{
    private readonly CsvDatasetRowReader _reader = new();

    [Fact]
    public void ValidFile_ReturnsEveryRowWithoutIssues()
    {
        var result = ReadFile("valid.csv");

        Assert.Equal(new[] { "timestamp", "level", "flow", "attack" }, result.Columns);
        Assert.Equal(4, result.Rows.Count);
        Assert.Empty(result.Issues);

        var first = result.Rows[0];
        Assert.Equal(2, first.RowNumber);
        Assert.Equal(new DateTimeOffset(2026, 1, 1, 10, 0, 0, TimeSpan.Zero), first.Timestamp);
        Assert.Equal("50.0", first.Cells["level"]);
    }

    // AT-SC-09: the bad row is named and its values are not used.
    [Fact]
    public void InvalidTimestamp_IsReportedWithItsRowNumber_AndTheRowIsSkipped()
    {
        var result = ReadFile("invalid-timestamp.csv");

        Assert.Equal(new long[] { 2, 4 }, result.Rows.Select(row => row.RowNumber));
        var issue = Assert.Single(result.Issues);
        Assert.Equal(3, issue.RowNumber);
        Assert.Equal("timestamp", issue.Column);
        Assert.Equal(RowIssueKind.InvalidTimestamp, issue.Kind);
    }

    [Fact]
    public void RowEarlierThanThePreviousOne_IsReportedAsOutOfOrder()
    {
        var result = ReadFile("out-of-order.csv");

        Assert.Equal(new long[] { 2, 3, 5 }, result.Rows.Select(row => row.RowNumber));
        var issue = Assert.Single(result.Issues);
        Assert.Equal(4, issue.RowNumber);
        Assert.Equal(RowIssueKind.OutOfOrder, issue.Kind);
    }

    [Fact]
    public void RowWithWrongNumberOfValues_IsReportedForTheWholeRow()
    {
        var result = ReadFile("column-count.csv");

        Assert.Equal(new long[] { 2, 4 }, result.Rows.Select(row => row.RowNumber));
        var issue = Assert.Single(result.Issues);
        Assert.Equal(3, issue.RowNumber);
        Assert.Null(issue.Column);
        Assert.Equal(RowIssueKind.ColumnCountMismatch, issue.Kind);
    }

    [Fact]
    public void TimestampWithSpaceAndNoOffset_IsReadAsUtc()
    {
        var result = ReadFile("hai-style.csv");

        Assert.Empty(result.Issues);
        Assert.Equal(new DateTimeOffset(2026, 1, 1, 10, 0, 1, TimeSpan.Zero), result.Rows[1].Timestamp);
    }

    // Cell values are not judged here; the mapping step decides their quality.
    [Theory]
    [InlineData("missing-value.csv", 3)]
    [InlineData("out-of-range.csv", 3)]
    [InlineData("unknown-column.csv", 2)]
    [InlineData("gap.csv", 4)]
    public void CellProblems_AreLeftToTheMappingStep(string fileName, int expectedRows)
    {
        var result = ReadFile(fileName);

        Assert.Equal(expectedRows, result.Rows.Count);
        Assert.Empty(result.Issues);
    }

    [Fact]
    public void EmptyCell_StaysEmptyText()
    {
        var result = ReadFile("missing-value.csv");

        Assert.Equal(string.Empty, result.Rows[1].Cells["level"]);
    }

    [Theory]
    [InlineData("")]
    [InlineData("time,level\n2026-01-01T10:00:00Z,50.0\n")]
    [InlineData("timestamp,level,level\n2026-01-01T10:00:00Z,50.0,51.0\n")]
    public void FileThatIsNotADataset_FailsWithFormatError(string content)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(content));

        Assert.Throws<DatasetFormatException>(() => _reader.Read(stream, "timestamp"));
    }

    [Fact]
    public void Reader_LeavesTheSourceStreamOpen()
    {
        using var stream = File.OpenRead(TestFile("valid.csv"));

        _reader.Read(stream, "timestamp");

        Assert.True(stream.CanRead);
    }

    // The two ways of reading a file must agree: the import takes every row at once, a replay streams them, and a
    // row is accepted or refused by the same rules either way.
    [Theory]
    [InlineData("valid.csv", "timestamp")]
    [InlineData("invalid-timestamp.csv", "timestamp")]
    [InlineData("out-of-order.csv", "timestamp")]
    [InlineData("column-count.csv", "timestamp")]
    [InlineData("missing-value.csv", "timestamp")]
    [InlineData("gap.csv", "timestamp")]
    [InlineData("hai-segment.csv", "time")]
    public void StreamedRows_AreTheRowsReadAtOnce(string fileName, string timestampColumn)
    {
        var expected = ReadFile(fileName, timestampColumn).Rows;
        var streamed = StreamFile(fileName, timestampColumn);

        Assert.Equal(expected.Select(row => row.RowNumber), streamed.Select(row => row.RowNumber));
        Assert.Equal(expected.Select(row => row.Timestamp), streamed.Select(row => row.Timestamp));
        Assert.Equal(
            expected.Select(row => string.Join('|', row.Cells.OrderBy(cell => cell.Key, StringComparer.Ordinal))),
            streamed.Select(row => string.Join('|', row.Cells.OrderBy(cell => cell.Key, StringComparer.Ordinal))));
    }

    // Streaming has to mean streaming, otherwise it buys nothing: a caller that stops after two rows must not pay
    // for the rest of the file. The real HAI files are hundreds of thousands of rows long.
    [Fact]
    public void StreamedRows_LeaveTheRestOfTheFileUnread_WhenTheCallerStopsEarly()
    {
        var content = new StringBuilder("timestamp,level\n");
        for (var row = 0; row < 5000; row++)
        {
            content.Append("2026-01-01T10:00:00Z,").Append(row).Append('\n');
        }

        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(content.ToString()));

        var first = _reader.ReadRows(stream, "timestamp").Take(2).ToList();

        Assert.Equal(2, first.Count);
        Assert.True(stream.Position < stream.Length, $"read {stream.Position} of {stream.Length} bytes");
    }

    [Fact]
    public void StreamedRows_FailWithFormatError_WhenTheFileIsNotADataset()
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("time,level\n2026-01-01T10:00:00Z,50.0\n"));

        Assert.Throws<DatasetFormatException>(() => _reader.ReadRows(stream, "timestamp").ToList());
    }

    [Fact]
    public void StreamedRows_LeaveTheSourceStreamOpen()
    {
        using var stream = File.OpenRead(TestFile("valid.csv"));

        _reader.ReadRows(stream, "timestamp").ToList();

        Assert.True(stream.CanRead);
    }

    private IReadOnlyList<DatasetRow> StreamFile(string fileName, string timestampColumn)
    {
        using var stream = File.OpenRead(TestFile(fileName));
        return _reader.ReadRows(stream, timestampColumn).ToList();
    }

    private DatasetReadResult ReadFile(string fileName, string timestampColumn)
    {
        using var stream = File.OpenRead(TestFile(fileName));
        return _reader.Read(stream, timestampColumn);
    }

    private DatasetReadResult ReadFile(string fileName) => ReadFile(fileName, "timestamp");

    private static string TestFile(string fileName) =>
        Path.Combine(AppContext.BaseDirectory, "TestData", fileName);
}
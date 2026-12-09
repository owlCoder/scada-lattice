using ScadaLattice.DatasetTests.Support;

namespace ScadaLattice.DatasetTests.Model;

public sealed class DatasetTests
{
    [Fact]
    public void Lists_AreCopied_SoTheDatasetCannotChangeLater()
    {
        var columns = new List<string> { "timestamp", "level" };

        var dataset = DatasetExamples.Create(columns: columns);
        columns.Add("flow");

        Assert.Equal(new[] { "timestamp", "level" }, dataset.Columns);
        Assert.False(dataset.Columns is string[], "The columns must not be a mutable array.");
    }

    [Fact]
    public void Dataset_WithoutValidRows_IsRejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => DatasetExamples.Create(rowCount: 0));
    }

    [Fact]
    public void TimestampColumn_MustBeOneOfTheColumns()
    {
        Assert.Throws<ArgumentException>(() => DatasetExamples.Create(timestampColumn: "time"));
    }

    [Fact]
    public void LastTimestamp_CannotBeEarlierThanTheFirst()
    {
        Assert.Throws<ArgumentException>(() => DatasetExamples.Create(
            firstTimestamp: DatasetExamples.Start,
            lastTimestamp: DatasetExamples.Start.AddSeconds(-1)));
    }

    [Fact]
    public void Dataset_WithoutProject_IsRejected()
    {
        Assert.Throws<ArgumentException>(() => DatasetExamples.Create(projectId: Guid.Empty));
    }
}

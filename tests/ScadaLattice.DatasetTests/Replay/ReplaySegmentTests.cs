using ScadaLattice.DatasetTests.Support;
using ScadaLattice.Domain.Datasets;

namespace ScadaLattice.DatasetTests.Replay;

public sealed class ReplaySegmentTests
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset End = Start.AddHours(1);

    [Fact]
    public void ASegment_HoldsItsOwnBoundsAndNothingOutside()
    {
        var segment = ReplaySegment.Create(Start, End);

        Assert.True(segment.Contains(Start));
        Assert.True(segment.Contains(End));
        Assert.False(segment.Contains(Start.AddTicks(-1)));
        Assert.False(segment.Contains(End.AddTicks(1)));
    }

    [Fact]
    public void ASegment_CannotEndBeforeItBegins()
    {
        Assert.Throws<ArgumentException>(() => ReplaySegment.Create(Start, Start.AddTicks(-1)));
    }

    [Fact]
    public void BothBounds_AreUtc()
    {
        var local = new DateTimeOffset(2026, 1, 1, 10, 0, 0, TimeSpan.FromHours(1));

        Assert.Throws<ArgumentException>(() => ReplaySegment.Create(local, End));
        Assert.Throws<ArgumentException>(() => ReplaySegment.Create(Start, local));
    }

    [Fact]
    public void WholeOf_ADataset_RunsFromItsFirstRowToItsLast()
    {
        var dataset = DatasetExamples.Create();

        var segment = ReplaySegment.WholeOf(dataset);

        Assert.Equal(dataset.FirstTimestamp, segment.From);
        Assert.Equal(dataset.LastTimestamp, segment.To);
    }
}

using ScadaLattice.Domain.Datasets;

namespace ScadaLattice.DatasetTests.Replay;

public sealed class ReplayClockTests
{
    private static readonly DateTimeOffset SegmentStart = new(2026, 1, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset SegmentEnd = SegmentStart.AddHours(1);
    private static readonly DateTimeOffset StartedAt = new(2026, 3, 5, 8, 30, 0, TimeSpan.Zero);

    private static readonly ReplaySegment Segment = ReplaySegment.Create(SegmentStart, SegmentEnd);

    [Fact]
    public void AtTheMomentItStarts_AReplayIsAtTheBeginningOfItsSegment()
    {
        Assert.Equal(SegmentStart, ReplayClock.DatasetTimeAt(Segment, ReplaySpeed.Real, StartedAt, StartedAt));
    }

    // A clock that shows a moment before the replay started must not move the replay backwards into rows
    // that are not in the segment.
    [Fact]
    public void BeforeItStarts_AReplayIsStillAtTheBeginning()
    {
        var reached = ReplayClock.DatasetTimeAt(Segment, ReplaySpeed.SixtyTimes, StartedAt, StartedAt.AddSeconds(-5));

        Assert.Equal(SegmentStart, reached);
    }

    [Theory]
    [InlineData(1, 30, 30)]
    [InlineData(10, 30, 300)]
    [InlineData(60, 30, 1800)]
    public void DatasetTime_AdvancesBySpeedTimesRealTime(int factor, int realSeconds, int datasetSeconds)
    {
        var reached = ReplayClock.DatasetTimeAt(
            Segment,
            ReplaySpeed.Of(factor),
            StartedAt,
            StartedAt.AddSeconds(realSeconds));

        Assert.Equal(SegmentStart.AddSeconds(datasetSeconds), reached);
    }

    [Theory]
    [InlineData(1, 60, 60)]
    [InlineData(10, 60, 6)]
    [InlineData(60, 600, 10)]
    public void ARow_ComesDueWhenItsDatasetTimeIsReached(int factor, int datasetSeconds, int realSeconds)
    {
        var due = ReplayClock.DueAt(
            Segment,
            ReplaySpeed.Of(factor),
            StartedAt,
            SegmentStart.AddSeconds(datasetSeconds));

        Assert.Equal(StartedAt.AddSeconds(realSeconds), due);
    }

    [Fact]
    public void TheFirstRowOfTheSegment_IsDueAsSoonAsTheReplayStarts()
    {
        Assert.Equal(StartedAt, ReplayClock.DueAt(Segment, ReplaySpeed.Real, StartedAt, SegmentStart));
    }

    // Both directions of the formula must agree: at the moment a row comes due, the replay has reached it.
    [Theory]
    [InlineData(1)]
    [InlineData(10)]
    [InlineData(60)]
    public void DueAt_AndDatasetTimeAt_AgreeOnEveryRow(int factor)
    {
        var speed = ReplaySpeed.Of(factor);

        for (int second = 0; second <= 3600; second += 137)
        {
            var row = SegmentStart.AddSeconds(second);
            var due = ReplayClock.DueAt(Segment, speed, StartedAt, row);

            Assert.True(ReplayClock.DatasetTimeAt(Segment, speed, StartedAt, due) >= row);
        }
    }

    [Fact]
    public void SimulatedTime_IsMeasuredFromTheStartOfTheSegment()
    {
        Assert.Equal(TimeSpan.Zero, ReplayClock.SimulatedAt(Segment, SegmentStart));
        Assert.Equal(TimeSpan.FromSeconds(90), ReplayClock.SimulatedAt(Segment, SegmentStart.AddSeconds(90)));
    }
}

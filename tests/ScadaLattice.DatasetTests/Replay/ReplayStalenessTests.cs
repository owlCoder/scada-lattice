using ScadaLattice.Application.Datasets;
using ScadaLattice.DatasetTests.Support;
using ScadaLattice.Domain.Datasets;
using ScadaLattice.Domain.Tags;

namespace ScadaLattice.DatasetTests.Replay;

/// <summary>
/// What a replay does when the file stops bringing new values for a while. The file <c>gap.csv</c> has rows at
/// 0, 1 and 2 seconds and then nothing until 30, so with a freshness limit of five seconds every tag goes stale
/// inside that gap and is fresh again from the row that ends it.
/// </summary>
public sealed class ReplayStalenessTests : IDisposable
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(5);

    private readonly DatasetReplayWorkbench _bench = new();

    public void Dispose() => _bench.Dispose();

    [Fact]
    public async Task AValueOlderThanTheLimit_IsSentAgainAsStale()
    {
        var replay = await _bench.ImportAndOpenAsync("gap.csv", staleAfter: Limit);

        replay.Start();
        _bench.Clock.AdvanceSeconds(30);
        replay.Tick();

        var stale = Stale();

        Assert.Equal(2, stale.Count);
        Assert.All(stale, reading => Assert.Equal(TimeSpan.FromSeconds(7), reading.SimulatedAt));
    }

    // The reading repeats the value and the sequence of the row it came from: the tag shows the same value, now
    // marked unreliable, and nothing newer is overwritten.
    [Fact]
    public async Task AStaleReading_RepeatsTheLastValueAndItsSequence()
    {
        var replay = await _bench.ImportAndOpenAsync("gap.csv", staleAfter: Limit);

        replay.Start();
        _bench.Clock.AdvanceSeconds(30);
        replay.Tick();

        var readings = _bench.Sink.Readings;
        var lastGood = readings.Last(reading => reading.Quality == TagQuality.Good && reading.Sequence == 4);
        var stale = Stale().First(reading => reading.TagId == lastGood.TagId);

        Assert.Equal(lastGood.Value, stale.Value);
        Assert.Equal(lastGood.Sequence, stale.Sequence);
        Assert.Equal(TagQuality.Stale, stale.Quality);
    }

    [Fact]
    public async Task WithoutAFreshnessLimit_NothingGoesStale()
    {
        var replay = await _bench.ImportAndOpenAsync("gap.csv");

        replay.Start();
        _bench.Clock.AdvanceSeconds(30);
        replay.Tick();

        Assert.Empty(Stale());
        Assert.Equal(8, _bench.Sink.Readings.Count);
    }

    [Fact]
    public async Task AFileWithoutGaps_SendsNoStaleReading()
    {
        var replay = await _bench.ImportAndOpenAsync("valid.csv", staleAfter: Limit);

        replay.Start();
        _bench.Clock.AdvanceSeconds(3);
        replay.Tick();

        Assert.Empty(Stale());
    }

    // One gap, one stale reading per tag: a tag does not report the same gap again on every tick.
    [Fact]
    public async Task OneGap_IsReportedOnce()
    {
        var replay = await _bench.ImportAndOpenAsync("gap.csv", staleAfter: Limit);

        replay.Start();
        replay.Tick();

        for (int second = 0; second < 30; second++)
        {
            _bench.Clock.AdvanceSeconds(1);
            replay.Tick();
        }

        Assert.Equal(2, Stale().Count);
    }

    // The record of the gap does not depend on how the ticks fall: one long tick sees the same gap as thirty
    // short ones, which is what keeps two replays comparable.
    [Fact]
    public async Task TheGap_IsReportedWhateverThePaceOfTheTicks()
    {
        var byOneTick = new RecordingReadingSink();
        var datasetId = await _bench.ImportAsync("gap.csv");
        var coarse = await _bench.OpenAsync(datasetId, staleAfter: Limit, sink: byOneTick);

        coarse.Start();
        _bench.Clock.AdvanceSeconds(30);
        coarse.Tick();

        var byManyTicks = new RecordingReadingSink();
        var fine = await _bench.OpenAsync(datasetId, staleAfter: Limit, sink: byManyTicks);

        fine.Start();
        for (int second = 0; second < 30; second++)
        {
            _bench.Clock.AdvanceSeconds(1);
            fine.Tick();
        }

        Assert.Equal(byOneTick.Fingerprint(), byManyTicks.Fingerprint());
    }

    // There is nothing to repeat for a tag whose last row had no usable value: its current reading is BAD, and a
    // BAD reading is already not shown as reliable.
    [Fact]
    public async Task ATagWhoseLastValueWasUnusable_SendsNoStaleReading()
    {
        var replay = await _bench.ImportAndOpenAsync("missing-value.csv", staleAfter: TimeSpan.FromMilliseconds(500));

        replay.Start();
        _bench.Clock.AdvanceSeconds(3);
        replay.Tick();

        var bad = _bench.Sink.Readings.Where(reading => reading.Quality == TagQuality.Bad).ToList();

        Assert.NotEmpty(bad);
        Assert.DoesNotContain(Stale(), reading => bad.Any(missing => missing.TagId == reading.TagId && missing.Sequence == reading.Sequence));
    }

    [Fact]
    public async Task AFreshnessLimitOfNothing_IsRefused()
    {
        var datasetId = await _bench.ImportAsync("gap.csv");

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => _bench.OpenAsync(datasetId, staleAfter: TimeSpan.Zero));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => _bench.OpenAsync(datasetId, staleAfter: TimeSpan.FromSeconds(-1)));
    }

    private IReadOnlyList<TagReading> Stale() =>
        _bench.Sink.Readings.Where(reading => reading.Quality == TagQuality.Stale).ToList();
}

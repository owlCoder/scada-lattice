using ScadaLattice.Application.Datasets;
using ScadaLattice.DatasetTests.Support;
using ScadaLattice.Domain.Datasets;
using ScadaLattice.Domain.Tags;

namespace ScadaLattice.DatasetTests.Replay;

/// <summary>
/// The replay of an imported dataset: a real import first, then the rows out of the stored file as readings.
/// Time passes only because the test moves the clock, so every reading here is deliberate.
/// </summary>
public sealed class DatasetReplayTests : IDisposable
{
    private static readonly DateTimeOffset StartedAt = DatasetReplayWorkbench.StartedAt;
    private static readonly DateTimeOffset FirstRow = DatasetReplayWorkbench.FirstRow;

    private readonly DatasetReplayWorkbench _bench = new();
    private readonly RecordingReadingSink _sink;
    private readonly MovableTimeProvider _clock;

    public DatasetReplayTests()
    {
        _sink = _bench.Sink;
        _clock = _bench.Clock;
    }

    public void Dispose() => _bench.Dispose();

    [Fact]
    public async Task ARow_IsNotPublishedBeforeItsTimeHasCome()
    {
        var replay = await Replay();

        replay.Start();
        int published = replay.Tick();

        Assert.Equal(1, published);
        Assert.Equal(ReplayState.Running, replay.State);
        Assert.Equal(new[] { 2L, 2L }, _sink.Readings.Select(reading => reading.Sequence));
    }

    [Fact]
    public async Task EveryRowOfTheSegment_IsPublishedOnce()
    {
        var replay = await Replay();

        replay.Start();
        _clock.AdvanceSeconds(3);
        int published = replay.Tick();

        Assert.Equal(4, published);
        Assert.Equal(8, _sink.Readings.Count);
        Assert.Equal(new[] { 2L, 2L, 3L, 3L, 4L, 4L, 5L, 5L }, _sink.Readings.Select(reading => reading.Sequence));
        Assert.Equal(0, replay.Tick());
    }

    // Two times, never one: the simulated time belongs to the file, the received time to the moment of sending.
    [Fact]
    public async Task AReading_CarriesTheTimeFromTheFileAndTheRealMomentOfSending()
    {
        var replay = await Replay();

        replay.Start();
        _clock.AdvanceSeconds(1);
        replay.Tick();

        var level = _sink.Readings.Where(reading => reading.Value is not null).ToList();

        Assert.Equal(TimeSpan.Zero, level[0].SimulatedAt);
        Assert.Equal(TimeSpan.FromSeconds(1), level[2].SimulatedAt);
        Assert.All(level, reading => Assert.Equal(StartedAt.AddSeconds(1), reading.ReceivedAt));
    }

    [Fact]
    public async Task AColumnThatMarksAnAttack_IsNeverPublished()
    {
        var replay = await Replay();

        replay.Start();
        _clock.AdvanceSeconds(3);
        replay.Tick();

        var tagIds = await TagIds();

        Assert.Equal(2, tagIds.Count);
        Assert.All(_sink.Readings, reading => Assert.Contains(reading.TagId, tagIds));
    }

    [Theory]
    [InlineData(1, 1, 2)]
    [InlineData(10, 1, 4)]
    [InlineData(60, 1, 4)]
    public async Task Speed_DecidesHowManyRowsAreOutAfterASecond(int factor, int realSeconds, int expectedRows)
    {
        var replay = await Replay(speed: ReplaySpeed.Of(factor));

        replay.Start();
        _clock.AdvanceSeconds(realSeconds);

        Assert.Equal(expectedRows, replay.Tick());
    }

    // A pause must cost nothing and skip nothing: the row that was next is still next, however long the pause was.
    [Fact]
    public async Task APause_KeepsThePositionAndSkipsNoRow()
    {
        var replay = await Replay();

        replay.Start();
        replay.Tick();
        _clock.AdvanceSeconds(1);
        replay.Pause();

        Assert.Equal(0, replay.Tick());

        _clock.AdvanceSeconds(600);
        replay.Resume();

        Assert.Equal(1, replay.Tick());
        Assert.Equal(new[] { 2L, 2L, 3L, 3L }, _sink.Readings.Select(reading => reading.Sequence));
    }

    [Fact]
    public async Task AReset_PlaysTheSegmentFromItsFirstRowAgain()
    {
        var replay = await Replay();

        replay.Start();
        _clock.AdvanceSeconds(3);
        replay.Tick();
        replay.Reset();

        Assert.Equal(ReplayState.Ready, replay.State);
        Assert.Equal(0, replay.CursorRow);

        replay.Start();
        _clock.AdvanceSeconds(3);

        Assert.Equal(4, replay.Tick());
        Assert.Equal(16, _sink.Readings.Count);
    }

    [Fact]
    public async Task AStoppedReplay_PublishesNothingMore()
    {
        var replay = await Replay();

        replay.Start();
        replay.Tick();
        replay.Stop();
        _clock.AdvanceSeconds(600);

        Assert.Equal(0, replay.Tick());
        Assert.Equal(ReplayState.Stopped, replay.State);
        Assert.Equal(2, _sink.Readings.Count);
    }

    [Fact]
    public async Task WhenTheRowsRunOut_TheReplayIsFinished()
    {
        var replay = await Replay();

        replay.Start();
        _clock.AdvanceSeconds(3);
        replay.Tick();

        Assert.Equal(ReplayState.Finished, replay.State);
        Assert.Equal(5, replay.CursorRow);
    }

    [Fact]
    public async Task ASegment_PlaysOnlyItsOwnRows()
    {
        var segment = ReplaySegment.Create(FirstRow.AddSeconds(1), FirstRow.AddSeconds(2));
        var replay = await Replay(segment);

        replay.Start();
        _clock.AdvanceSeconds(3);
        replay.Tick();

        Assert.Equal(new[] { 3L, 3L, 4L, 4L }, _sink.Readings.Select(reading => reading.Sequence));
        Assert.Equal(TimeSpan.Zero, _sink.Readings[0].SimulatedAt);
    }

    // The strongest test of the whole part: a dataset is a file, so two replays of one segment must produce the
    // same readings, not merely close ones. The real moment of sending is left out - only it may differ.
    [Fact]
    public async Task TwoReplaysOfOneSegment_PublishTheSameReadings()
    {
        var datasetId = await Import("valid.csv");

        var first = await ReplayOf(datasetId);
        first.Start();
        _clock.AdvanceSeconds(3);
        first.Tick();
        var firstRun = _sink.Fingerprint();

        var secondSink = new RecordingReadingSink();
        var second = await ReplayOf(datasetId, secondSink);
        second.Start();
        _clock.AdvanceSeconds(3);
        second.Tick();

        Assert.Equal(firstRun, secondSink.Fingerprint());
        Assert.Equal(8, firstRun.Count);
    }

    // A cell the import reported as unusable still belongs to the history of the tag, with the quality that says so.
    [Fact]
    public async Task ACellThatCannotBeUsed_IsPublishedAsBadRatherThanDropped()
    {
        var replay = await Replay(fileName: "missing-value.csv");

        replay.Start();
        _clock.AdvanceSeconds(3);
        replay.Tick();

        var bad = _sink.Readings.Where(reading => reading.Quality == TagQuality.Bad).ToList();

        Assert.NotEmpty(bad);
        Assert.All(bad, reading => Assert.Null(reading.Value));
        Assert.All(_sink.Readings.Where(reading => reading.Quality == TagQuality.Good), reading => Assert.NotNull(reading.Value));
    }

    [Fact]
    public async Task AReplayThatWasNeverStarted_PublishesNothing()
    {
        var replay = await Replay();

        _clock.AdvanceSeconds(600);

        Assert.Equal(0, replay.Tick());
        Assert.Equal(ReplayState.Ready, replay.State);
        Assert.Empty(_sink.Readings);
    }

    // A segment can be chosen outside the rows of the file; such a replay has nothing to play and says so at once,
    // rather than waiting for rows that will never come.
    [Fact]
    public async Task ASegmentWithoutRows_IsFinishedOnTheFirstTick()
    {
        var segment = ReplaySegment.Create(FirstRow.AddDays(1), FirstRow.AddDays(2));
        var replay = await Replay(segment);

        replay.Start();

        Assert.Equal(0, replay.Tick());
        Assert.Equal(ReplayState.Finished, replay.State);
        Assert.Equal(0, replay.CursorRow);
        Assert.Empty(_sink.Readings);
    }

    // A file that cannot be read is not a segment without rows. The replay has to stay where it was, so that the
    // error is reported as an error and the start can be tried again; a replay that went Running on rows it never
    // read would report the file as played out on its first tick.
    [Fact]
    public async Task WhenTheFileCannotBeRead_TheReplayStaysReady()
    {
        var datasetId = await Import("valid.csv");
        var replay = await _bench.OpenAsync(datasetId, files: new UnreadableDatasetFileStore(_bench.Files));

        Assert.Throws<IOException>(replay.Start);
        Assert.Equal(ReplayState.Ready, replay.State);
        Assert.Equal(0, replay.CursorRow);

        _clock.AdvanceSeconds(600);

        Assert.Equal(0, replay.Tick());
        Assert.Equal(ReplayState.Ready, replay.State);
        Assert.Empty(_sink.Readings);
    }

    private Task<DatasetReplay> Replay(
        ReplaySegment? segment = null,
        ReplaySpeed? speed = null,
        string fileName = "valid.csv") =>
        _bench.ImportAndOpenAsync(fileName, segment, speed);

    private Task<DatasetReplay> ReplayOf(Guid datasetId, RecordingReadingSink? sink = null) =>
        _bench.OpenAsync(datasetId, sink: sink);

    private Task<Guid> Import(string fileName) => _bench.ImportAsync(fileName);

    private Task<IReadOnlyList<Guid>> TagIds() => _bench.TagIdsAsync();
}

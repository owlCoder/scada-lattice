using ScadaLattice.Application.Datasets;
using ScadaLattice.DatasetTests.Mapping;
using ScadaLattice.DatasetTests.Support;
using ScadaLattice.Domain.Datasets;
using ScadaLattice.Domain.Project;
using ScadaLattice.Domain.Tags;
using ScadaLattice.Infrastructure.Datasets;
using ScadaLattice.Infrastructure.Datasets.InMemory;
using ScadaLattice.Infrastructure.ProjectRepository;
using ScadaLattice.Infrastructure.ProjectRepository.InMemory;
using ScadaLattice.Infrastructure.TagRegistry.InMemory;

namespace ScadaLattice.DatasetTests.Replay;

/// <summary>
/// The replay of an imported dataset: a real import first, then the rows out of the stored file as readings.
/// Time passes only because the test moves the clock, so every reading here is deliberate.
/// </summary>
public sealed class DatasetReplayTests : IDisposable
{
    private const string User = "engineer-1";

    private static readonly DateTimeOffset ImportedAt = new(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset StartedAt = new(2026, 12, 9, 13, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset FirstRow = new(2026, 1, 1, 10, 0, 0, TimeSpan.Zero);

    private readonly string _root = Path.Combine(Path.GetTempPath(), "scada-lattice-replay-" + Guid.NewGuid().ToString("N"));
    private readonly Guid _projectId = Guid.NewGuid();
    private readonly InMemoryProjectStore _projectStore = new();
    private readonly InMemoryProjectRepository _projects;
    private readonly InMemoryTagStore _tagStore = new();
    private readonly InMemoryTagRegistry _tags;
    private readonly InMemoryDatasetStore _datasetStore = new();
    private readonly InMemoryDatasetRepository _datasets;
    private readonly LocalDatasetFileStore _files;
    private readonly MovableTimeProvider _clock = new(StartedAt);
    private readonly RecordingReadingSink _sink = new();

    public DatasetReplayTests()
    {
        _projects = new InMemoryProjectRepository(_projectStore);
        _tags = new InMemoryTagRegistry(_tagStore);
        _datasets = new InMemoryDatasetRepository(_datasetStore);
        _files = new LocalDatasetFileStore(_root);

        var createdAt = new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
        var project = ScadaProject.Create(_projectId, "Postrojenje A", "owner-1", "owner-1", createdAt, ProjectConfigChangeReason.Created);
        _projects.SaveAsync(project, ProjectConfigVersions.NotStored).GetAwaiter().GetResult();
    }

    public void Dispose()
    {
        if (!Directory.Exists(_root))
        {
            return;
        }

        // A stored dataset file is read-only - that is how SC-11 keeps the source unchanged - and Windows
        // refuses to delete it until the attribute is cleared.
        foreach (var file in Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories))
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }

        Directory.Delete(_root, recursive: true);
    }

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

    private async Task<DatasetReplay> Replay(
        ReplaySegment? segment = null,
        ReplaySpeed? speed = null,
        string fileName = "valid.csv")
    {
        var datasetId = await Import(fileName);

        return await ReplayOf(datasetId, _sink, segment, speed);
    }

    private async Task<DatasetReplay> ReplayOf(
        Guid datasetId,
        RecordingReadingSink? sink = null,
        ReplaySegment? segment = null,
        ReplaySpeed? speed = null)
    {
        var dataset = await _datasets.GetAsync(datasetId);
        Assert.NotNull(dataset);

        return await DatasetReplay.OpenAsync(
            dataset,
            segment ?? ReplaySegment.WholeOf(dataset),
            speed ?? ReplaySpeed.Real,
            _files,
            new CsvDatasetRowReader(),
            _tags,
            sink ?? _sink,
            _clock);
    }

    private async Task<Guid> Import(string fileName)
    {
        var handler = new ImportDatasetHandler(
            _files,
            new CsvDatasetRowReader(),
            _datasets,
            new DatasetTagRegistrar(_tags),
            new ProjectLookup(_projects),
            new InMemoryUnitOfWork(_projectStore, new IInMemoryTransactionParticipant[] { _tagStore, _datasetStore }),
            new FixedTimeProvider(ImportedAt));

        var command = new ImportDatasetCommand(
            _projectId,
            fileName,
            new MemoryStream(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "TestData", fileName))),
            new[]
            {
                Columns.Timestamp("timestamp"),
                Columns.Float("level", "tank.level"),
                Columns.Float("flow", "tank.flow"),
                Columns.Label("attack")
            },
            User);

        var result = await handler.HandleAsync(command);

        return result.DatasetId;
    }

    private async Task<IReadOnlyList<Guid>> TagIds()
    {
        var tags = await _tags.ListAsync(_projectId);

        return tags.Select(tag => tag.Id).ToList();
    }
}

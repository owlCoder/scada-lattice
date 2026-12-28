using System.Collections.Concurrent;
using System.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using ScadaLattice.Application.Tags.Storage;
using ScadaLattice.Application.Tags.Telemetry;
using ScadaLattice.Domain.Tags;
using ScadaLattice.Domain.Tags.Quality;
using ScadaLattice.Infrastructure.CurrentTagValues.Postgres;
using ScadaLattice.Infrastructure.ProjectRepository.Postgres;
using ScadaLattice.Infrastructure.TagRegistry.Postgres;
using ScadaLattice.Simulators.Sdk;
using ScadaLattice.TagTests.Support;

namespace ScadaLattice.TagTests.Storage;

/// <summary>What only the PostgreSQL store has to prove: exact storage, the link to the tag, races and the load.</summary>
public sealed class PostgresCurrentTagValueTests : IClassFixture<PostgresTagDatabase>, IAsyncLifetime
{
    private readonly PostgresTagDatabase _database;
    private readonly ProjectDbContext _project;
    private readonly PostgresTagRegistry _registry;
    private readonly PostgresCurrentTagValueStore _store;

    public PostgresCurrentTagValueTests(PostgresTagDatabase database)
    {
        _database = database;
        _project = database.CreateProjectContext();
        _registry = new PostgresTagRegistry(new ProjectDbTransactionAccessor(_project));
        _store = new PostgresCurrentTagValueStore(database);
    }

    public Task InitializeAsync() => _database.ClearAsync();

    public async Task DisposeAsync() => await _project.DisposeAsync();

    [Fact]
    public async Task Every_type_of_value_is_read_back_without_loss()
    {
        var number = Tag("ratio", TagDataType.Float);
        var integer = Tag("count", TagDataType.Integer);
        var boolean = Tag("open", TagDataType.Boolean);
        var missing = Tag("broken", TagDataType.Float);
        await _registry.AddAsync(new[] { number, integer, boolean, missing });
        var readings = new[]
        {
            Reading(number, TagValue.Float(0.1), TagQuality.Uncertain),
            Reading(integer, TagValue.Integer(long.MaxValue), TagQuality.Good),
            Reading(boolean, TagValue.Boolean(false), TagQuality.Good),
            Reading(missing, null, TagQuality.Bad)
        };

        foreach (var reading in readings)
        {
            await _store.ApplyAsync(reading);
        }

        foreach (var reading in readings)
        {
            Assert.Equal(CurrentTagValue.Of(reading), await _store.GetAsync(TagExamples.ProjectId, reading.TagId));
        }

        static TagReading Reading(TagDefinition tag, TagValue? value, TagQuality quality) =>
            TagReading.Create(tag, value, quality, long.MaxValue, TimeSpan.FromTicks(1_234_567), TagExamples.ReceivedAt);
    }

    [Fact]
    public async Task The_last_reliable_value_of_every_type_is_read_back_without_loss()
    {
        var number = Tag("ratio", TagDataType.Float);
        var integer = Tag("count", TagDataType.Integer);
        var boolean = Tag("open", TagDataType.Boolean);
        var values = new (TagDefinition Tag, TagValue Value)[]
        {
            (number, TagValue.Float(0.1)), (integer, TagValue.Integer(long.MaxValue)), (boolean, TagValue.Boolean(false))
        };
        await _registry.AddAsync(new[] { number, integer, boolean });

        foreach (var (tag, value) in values)
        {
            var good = Reading(tag, value, TagQuality.Good, second: 1, receivedAfterSeconds: 1);
            var bad = Reading(tag, null, TagQuality.Bad, second: 2, receivedAfterSeconds: 2);
            var repeat = Reading(tag, value, TagQuality.Good, second: 2, receivedAfterSeconds: 40, sequence: 3);
            await _store.ApplyAsync(good);
            await _store.ApplyAsync(bad);
            var expected = CurrentTagValue.Of(bad, CurrentTagValue.Of(good));
            Assert.Equal(expected, await _store.GetAsync(TagExamples.ProjectId, tag.Id));

            await _store.MarkStaleAsync(TagExamples.ProjectId, tag.Id, expected.MeasuredAt);
            await _store.ApplyAsync(repeat);
            Assert.Equal(expected.AsStale().Repeat(repeat), await _store.GetAsync(TagExamples.ProjectId, tag.Id));
        }

        static TagReading Reading(
            TagDefinition tag, TagValue? value, TagQuality quality, int second, int receivedAfterSeconds, long? sequence = null) =>
            TagReading.Create(
                tag, value, quality, sequence ?? second, TimeSpan.FromSeconds(second),
                TagExamples.ReceivedAt.AddSeconds(receivedAfterSeconds));
    }

    [Fact]
    public async Task Removing_the_source_removes_its_current_values()
    {
        var level = TagExamples.Level();
        await _registry.AddAsync(new[] { level });
        await _store.ApplyAsync(TagExamples.Reading(level, TagValue.Float(52.5)));

        await _registry.RemoveSourceAsync(TagExamples.ProjectId, TagExamples.InstanceA);

        Assert.Empty(await _store.ListAsync());
    }

    [Fact]
    public async Task A_reading_of_a_removed_tag_is_reported()
    {
        var level = TagExamples.Level();

        var exception = await Assert.ThrowsAsync<TagNotFoundException>(() =>
            _store.ApplyAsync(TagExamples.Reading(level, TagValue.Float(52.5))));

        Assert.Equal(level.Id, exception.TagId);
    }

    [Fact]
    public async Task A_new_measurement_is_never_left_stale_by_a_check_that_runs_at_the_same_time()
    {
        var level = TagExamples.Level();
        await _registry.AddAsync(new[] { level });
        await _store.ApplyAsync(Level(0));

        for (var second = 1; second <= 50; second++)
        {
            var old = TagExamples.ReceivedAt.AddSeconds(second - 1);
            await Task.WhenAll(
                _store.ApplyAsync(Level(second)),
                _store.MarkStaleAsync(TagExamples.ProjectId, level.Id, old));

            Assert.Equal(CurrentTagValue.Of(Level(second)), await _store.GetAsync(TagExamples.ProjectId, level.Id));
        }

        TagReading Level(int second) =>
            TagExamples.Reading(
                level, TagValue.Float(52.5), TagQuality.Good, second, second, TagExamples.ReceivedAt.AddSeconds(second));
    }

    /// <summary>
    /// NF-SC-02: 100 tags with one reading per second, from telemetry intake to the current value. Ten seconds of that load
    /// must take less than ten seconds, and every reading must reach the history exactly once.
    /// </summary>
    [Fact]
    public async Task One_hundred_tags_per_second_are_stored_in_time()
    {
        const int seconds = 10;
        var tags = Enumerable.Range(0, 100).Select(index => Tag($"tag-{index}", TagDataType.Float)).ToList();
        await _registry.AddAsync(tags);
        var intake = new TelemetryIntake(_registry, TimeProvider.System);
        var history = new HistoryStub();
        var recorder = new TagReadingRecorder(
            history, _store, new StepSequenceTracker(), NullLogger<TagReadingRecorder>.Instance);

        var elapsed = Stopwatch.StartNew();
        for (var second = 1; second <= seconds; second++)
        {
            var samples = tags.Select(tag => new TagSample(tag.Key, SimulatorValue.Float(second))).ToList();
            await recorder.RecordStepAsync(await intake.AcceptStepAsync(
                TagExamples.ProjectId, TagExamples.InstanceA, second, TimeSpan.FromSeconds(second), samples));
        }

        elapsed.Stop();
        var values = await _store.ListAsync();
        Assert.Equal(100, values.Count);
        Assert.All(values, value => Assert.Equal(seconds, value.Reading.Sequence));
        Assert.Equal(100 * seconds, history.Readings.Count);
        Assert.Equal(100 * seconds, history.Readings.Distinct().Count());
        Assert.True(
            elapsed.Elapsed < TimeSpan.FromSeconds(seconds), $"{seconds} s of telemetry took {elapsed.Elapsed.TotalSeconds:F1} s.");
    }

    private static TagDefinition Tag(string key, TagDataType dataType) =>
        TagDefinition.Create(
            Guid.NewGuid(), TagExamples.ProjectId, TagSourceKind.Simulator, TagExamples.InstanceA,
            key, dataType, TagAccess.Read);

    private sealed class HistoryStub : ITagReadingHistory
    {
        public ConcurrentQueue<(Guid TagId, long Sequence)> Readings { get; } = new();

        public Task AppendAsync(TagReading reading, CancellationToken cancellationToken = default)
        {
            Readings.Enqueue((reading.TagId, reading.Sequence));
            return Task.CompletedTask;
        }
    }
}

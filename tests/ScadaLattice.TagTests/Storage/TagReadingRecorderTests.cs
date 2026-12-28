using ScadaLattice.Application.Tags.Storage;
using ScadaLattice.Domain.Tags;
using ScadaLattice.Domain.Tags.Quality;
using ScadaLattice.Infrastructure.CurrentTagValues;
using ScadaLattice.Simulators.Sdk;
using ScadaLattice.TagTests.Support;
using ScadaLattice.TagTests.Telemetry;

namespace ScadaLattice.TagTests.Storage;

public sealed class TagReadingRecorderTests
{
    private readonly HistoryDouble _history = new();
    private readonly InMemoryCurrentTagValueStore _store = new();
    private readonly TagReadingRecorder _recorder;
    private readonly TagDefinition _level = TagExamples.Level();

    public TagReadingRecorderTests()
    {
        _recorder = new TagReadingRecorder(_history, _store);
    }

    [Fact]
    public async Task A_new_reading_goes_to_history_and_becomes_current()
    {
        var reading = Level(sequence: 10);

        Assert.Equal(ReadingOrderOutcome.Current, await _recorder.RecordAsync(reading));

        Assert.Equal(new[] { reading }, _history.Readings);
        Assert.Equal(reading, (await CurrentAsync())!.Reading);
    }

    [Fact]
    public async Task A_late_reading_goes_to_history_and_does_not_change_the_current_value()
    {
        var newer = Level(sequence: 11);
        var late = Level(sequence: 10);
        await _recorder.RecordAsync(newer);

        Assert.Equal(ReadingOrderOutcome.HistoryOnly, await _recorder.RecordAsync(late));

        Assert.Equal(new[] { newer, late }, _history.Readings);
        Assert.Equal(newer, (await CurrentAsync())!.Reading);
    }

    [Fact]
    public async Task A_bad_reading_goes_to_history_and_is_shown_as_bad()
    {
        await _recorder.RecordAsync(Level(sequence: 10));
        var bad = TagExamples.Reading(_level, TagValue.Float(150), TagQuality.Bad, sequence: 11, simulatedAtSeconds: 11);

        await _recorder.RecordAsync(bad);

        Assert.Equal(2, _history.Readings.Count);
        Assert.Equal(TagQuality.Bad, (await CurrentAsync())!.Quality);
    }

    [Fact]
    public async Task When_history_fails_the_current_value_is_unchanged_and_the_reading_can_be_recorded_again()
    {
        var first = Level(sequence: 10);
        var second = Level(sequence: 11);
        await _recorder.RecordAsync(first);

        _history.Fails = true;
        await Assert.ThrowsAsync<InvalidOperationException>(() => _recorder.RecordAsync(second));
        Assert.Equal(first, (await CurrentAsync())!.Reading);

        _history.Fails = false;
        Assert.Equal(ReadingOrderOutcome.Current, await _recorder.RecordAsync(second));
        Assert.Equal(second, (await CurrentAsync())!.Reading);
    }

    [Fact]
    public async Task A_simulator_step_passes_from_intake_to_history_and_current_values()
    {
        var flow = TagExamples.Flow();
        var fixture = await TelemetryIntakeFixture.WithAsync(_level, flow);

        var results = await fixture.Intake.AcceptStepAsync(
            TagExamples.ProjectId,
            TagExamples.InstanceA,
            sequence: 1,
            TimeSpan.FromSeconds(1),
            new[]
            {
                new TagSample(TagExamples.LevelKey, SimulatorValue.Float(52.5)),
                new TagSample("unknown", SimulatorValue.Float(1)),
                new TagSample(TagExamples.FlowKey, SimulatorValue.Float(0.05))
            });
        await _recorder.RecordStepAsync(results.Where(result => result.IsAccepted).Select(result => result.Reading!).ToList());

        Assert.Equal(
            new[] { _level.Id, flow.Id }.Order(), _history.Readings.Select(reading => reading.TagId).Order());
        Assert.Equal(TagValue.Float(52.5), (await CurrentAsync())!.Reading.Value);
        Assert.Equal(
            TagValue.Float(0.05), (await _store.GetAsync(TagExamples.ProjectId, flow.Id))!.Reading.Value);
    }

    [Fact]
    public async Task A_step_that_fails_can_be_recorded_again()
    {
        var step = new[] { Level(sequence: 10), TagExamples.Reading(TagExamples.Flow(), TagValue.Float(0.05)) };

        _history.Fails = true;
        await Assert.ThrowsAsync<InvalidOperationException>(() => _recorder.RecordStepAsync(step));
        Assert.Empty(await _store.ListAsync());

        _history.Fails = false;
        await _recorder.RecordStepAsync(step);
        Assert.Equal(2, (await _store.ListAsync()).Count);
    }

    private Task<CurrentTagValue?> CurrentAsync() => _store.GetAsync(TagExamples.ProjectId, _level.Id);

    private TagReading Level(long sequence) =>
        TagExamples.Reading(
            _level, TagValue.Float(52.5), TagQuality.Good, sequence, simulatedAtSeconds: sequence);

    private sealed class HistoryDouble : ITagReadingHistory
    {
        public List<TagReading> Readings { get; } = new();

        public bool Fails { get; set; }

        public Task AppendAsync(TagReading reading, CancellationToken cancellationToken = default)
        {
            if (Fails)
            {
                throw new InvalidOperationException("History is unavailable.");
            }

            lock (Readings)
            {
                Readings.Add(reading);
            }

            return Task.CompletedTask;
        }
    }
}

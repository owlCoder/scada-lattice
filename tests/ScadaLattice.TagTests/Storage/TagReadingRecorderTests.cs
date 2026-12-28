using Microsoft.Extensions.Logging;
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
    private readonly LogDouble _log = new();
    private readonly TagReadingRecorder _recorder;
    private readonly TagDefinition _level = TagExamples.Level();

    public TagReadingRecorderTests()
    {
        _recorder = new TagReadingRecorder(_history, _store, new StepSequenceTracker(), _log);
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
        await _recorder.RecordStepAsync(results);

        Assert.Equal(
            new[] { _level.Id, flow.Id }.Order(), _history.Readings.Select(reading => reading.TagId).Order());
        Assert.Equal(TagValue.Float(52.5), (await CurrentAsync())!.Reading.Value);
        Assert.Equal(
            TagValue.Float(0.05), (await _store.GetAsync(TagExamples.ProjectId, flow.Id))!.Reading.Value);
        var warning = Assert.Single(_log.Warnings);
        Assert.Contains("1 of 3", warning);
        Assert.Contains("unknown TAG_NOT_FOUND", warning);
    }

    [Fact]
    public async Task Late_readings_of_a_step_are_logged_once()
    {
        var flow = TagExamples.Flow();
        await _recorder.RecordStepAsync(Step(sequence: 11));
        Assert.Empty(_log.Warnings);

        await _recorder.RecordStepAsync(Step(sequence: 10));

        Assert.Contains("2 of 2", Assert.Single(_log.Warnings));

        TagReading[] Step(long sequence) => new[]
        {
            Level(sequence),
            TagExamples.Reading(flow, TagValue.Float(0.05), TagQuality.Good, sequence, simulatedAtSeconds: sequence)
        };
    }

    [Fact]
    public async Task Lost_steps_are_logged_and_a_rejected_step_is_not_lost()
    {
        var fixture = await TelemetryIntakeFixture.WithAsync(_level);

        await StepAsync(1, TagExamples.LevelKey);
        await StepAsync(5, TagExamples.LevelKey);
        Assert.Contains("3 steps", Assert.Single(_log.Warnings));

        _log.Warnings.Clear();
        await StepAsync(6, "unknown");
        await StepAsync(7, TagExamples.LevelKey);
        Assert.Contains("were rejected", Assert.Single(_log.Warnings));

        async Task StepAsync(long sequence, string key) =>
            await _recorder.RecordStepAsync(await fixture.Intake.AcceptStepAsync(
                TagExamples.ProjectId,
                TagExamples.InstanceA,
                sequence,
                TimeSpan.FromSeconds(sequence),
                new[] { new TagSample(key, SimulatorValue.Float(52.5)) }));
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

    private sealed class LogDouble : ILogger<TagReadingRecorder>
    {
        public List<string> Warnings { get; } = new();

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (logLevel == LogLevel.Warning)
            {
                Warnings.Add(formatter(state, exception));
            }
        }
    }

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

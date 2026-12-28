using ScadaLattice.Domain.Tags;
using ScadaLattice.Domain.Tags.Quality;
using ScadaLattice.TagTests.Support;

namespace ScadaLattice.TagTests.Quality;

/// <summary>
/// Tests every <see cref="ICurrentTagValueStore"/> must pass. The durable store inherits this class too.
/// </summary>
public abstract class CurrentTagValueStoreContractTests
{
    private static readonly Guid ProjectId = TagExamples.ProjectId;

    private readonly TagDefinition _level = TagExamples.Level();

    protected abstract ICurrentTagValueStore Store { get; }

    [Fact]
    public async Task A_tag_without_readings_has_no_current_value()
    {
        Assert.Null(await Store.GetAsync(ProjectId, _level.Id));
    }

    [Fact]
    public async Task A_newer_reading_replaces_the_current_value_and_an_older_one_does_not()
    {
        await Store.ApplyAsync(Level(sequence: 10));
        var newer = Level(sequence: 11);

        Assert.Equal(ReadingOrderOutcome.Current, await Store.ApplyAsync(newer));
        Assert.Equal(ReadingOrderOutcome.HistoryOnly, await Store.ApplyAsync(Level(sequence: 9)));
        Assert.Equal(ReadingOrderOutcome.Duplicate, await Store.ApplyAsync(Level(sequence: 11)));

        var current = await Store.GetAsync(ProjectId, _level.Id);
        Assert.Equal(newer, current!.Reading);
        Assert.Equal(TagQuality.Good, current.Quality);
    }

    [Fact]
    public async Task Readings_applied_at_the_same_time_leave_the_highest_sequence()
    {
        var readings = Enumerable.Range(1, 100).Select(sequence => Level(sequence)).Reverse();

        await Task.WhenAll(readings.Select(reading => Task.Run(() => Store.ApplyAsync(reading))));

        Assert.Equal(100, (await Store.GetAsync(ProjectId, _level.Id))!.Reading.Sequence);
    }

    [Fact]
    public async Task Marking_stale_keeps_the_reading()
    {
        var reading = Level(sequence: 10);
        await Store.ApplyAsync(reading);

        await Store.MarkStaleAsync(ProjectId, _level.Id, expectedMeasuredAt: TagExamples.ReceivedAt);

        Assert.Equal(CurrentTagValue.Of(reading).AsStale(), await Store.GetAsync(ProjectId, _level.Id));
    }

    [Fact]
    public async Task A_value_with_a_new_measurement_is_not_marked_stale()
    {
        await Store.ApplyAsync(Level(sequence: 10));
        await Store.ApplyAsync(Level(sequence: 11, receivedAfterSeconds: 5));

        await Store.MarkStaleAsync(ProjectId, _level.Id, expectedMeasuredAt: TagExamples.ReceivedAt);

        Assert.Equal(TagQuality.Good, (await Store.GetAsync(ProjectId, _level.Id))!.Quality);
    }

    [Fact]
    public async Task A_new_reading_makes_a_stale_value_fresh_again()
    {
        await Store.ApplyAsync(Level(sequence: 10));
        await Store.MarkStaleAsync(ProjectId, _level.Id, expectedMeasuredAt: TagExamples.ReceivedAt);

        await Store.ApplyAsync(Level(sequence: 11));

        Assert.Equal(TagQuality.Good, (await Store.GetAsync(ProjectId, _level.Id))!.Quality);
    }

    [Fact]
    public async Task A_late_reading_does_not_make_a_stale_value_fresh()
    {
        await Store.ApplyAsync(Level(sequence: 10));
        await Store.MarkStaleAsync(ProjectId, _level.Id, expectedMeasuredAt: TagExamples.ReceivedAt);

        await Store.ApplyAsync(Level(sequence: 9));
        await Store.ApplyAsync(Level(sequence: 10));

        Assert.Equal(TagQuality.Stale, (await Store.GetAsync(ProjectId, _level.Id))!.Quality);
    }

    [Fact]
    public async Task List_returns_the_current_value_of_every_tag_of_every_project()
    {
        var flow = TagExamples.Flow();
        var otherProject = TagExamples.Level(projectId: TagExamples.OtherProjectId);
        await Store.ApplyAsync(Level(sequence: 1));
        await Store.ApplyAsync(Level(sequence: 2));
        await Store.ApplyAsync(TagExamples.Reading(flow, TagValue.Float(0.05)));
        await Store.ApplyAsync(TagExamples.Reading(otherProject, TagValue.Float(70)));

        var all = await Store.ListAsync();

        Assert.Equal(
            new[] { _level.Id, flow.Id, otherProject.Id }.Order(),
            all.Select(value => value.Reading.TagId).Order());
        Assert.Equal(2, all.Single(value => value.Reading.TagId == _level.Id).Reading.Sequence);
    }

    [Fact]
    public async Task A_repeated_measurement_becomes_current_but_keeps_its_age()
    {
        var first = Level(sequence: 10);
        await Store.ApplyAsync(first);
        var repeat = Repeat(sequence: 11);

        Assert.Equal(ReadingOrderOutcome.Current, await Store.ApplyAsync(repeat));

        Assert.Equal(CurrentTagValue.Of(first).Repeat(repeat), await Store.GetAsync(ProjectId, _level.Id));
    }

    [Fact]
    public async Task A_repeat_of_the_old_measurement_is_still_marked_stale()
    {
        await Store.ApplyAsync(Level(sequence: 10));
        await Store.ApplyAsync(Repeat(sequence: 11));

        await Store.MarkStaleAsync(ProjectId, _level.Id, expectedMeasuredAt: TagExamples.ReceivedAt);

        Assert.Equal(TagQuality.Stale, (await Store.GetAsync(ProjectId, _level.Id))!.Quality);
    }

    [Fact]
    public async Task A_new_measurement_received_at_the_same_time_is_as_old_and_is_marked_too()
    {
        await Store.ApplyAsync(Level(sequence: 10));
        await Store.ApplyAsync(Level(sequence: 11));

        await Store.MarkStaleAsync(ProjectId, _level.Id, expectedMeasuredAt: TagExamples.ReceivedAt);

        Assert.Equal(TagQuality.Stale, (await Store.GetAsync(ProjectId, _level.Id))!.Quality);
    }

    [Fact]
    public async Task A_repeat_of_a_stale_value_stays_stale()
    {
        await Store.ApplyAsync(Level(sequence: 10));
        await Store.MarkStaleAsync(ProjectId, _level.Id, expectedMeasuredAt: TagExamples.ReceivedAt);

        await Store.ApplyAsync(Repeat(sequence: 11));

        Assert.Equal(TagQuality.Stale, (await Store.GetAsync(ProjectId, _level.Id))!.Quality);
    }

    [Fact]
    public async Task A_reading_with_a_newer_reading_time_after_a_repeat_is_a_new_measurement()
    {
        await Store.ApplyAsync(Level(sequence: 10));
        await Store.ApplyAsync(Repeat(sequence: 11));
        var newer = Level(sequence: 12, receivedAfterSeconds: 40);

        await Store.ApplyAsync(newer);

        Assert.Equal(CurrentTagValue.Of(newer), await Store.GetAsync(ProjectId, _level.Id));
    }

    [Fact]
    public async Task A_bad_value_is_shown_but_does_not_overwrite_the_last_reliable_value()
    {
        await Store.ApplyAsync(Level(sequence: 10));
        var bad = Unreliable(sequence: 11, TagValue.Float(250), TagQuality.Bad, receivedAfterSeconds: 1);

        await Store.ApplyAsync(bad);

        var current = await Store.GetAsync(ProjectId, _level.Id);
        Assert.Equal(bad, current!.Reading);
        Assert.Equal(TagQuality.Bad, current.Quality);
        Assert.Equal(new ReliableTagValue(TagValue.Float(52.5), TagExamples.ReceivedAt), current.LastReliable);
    }

    [Fact]
    public async Task The_last_reliable_value_survives_missing_and_uncertain_values_and_stale()
    {
        await Store.ApplyAsync(Level(sequence: 10));
        await Store.ApplyAsync(Unreliable(sequence: 11, null, TagQuality.Bad, receivedAfterSeconds: 1));
        await Store.ApplyAsync(Unreliable(sequence: 12, TagValue.Float(60), TagQuality.Uncertain, receivedAfterSeconds: 2));
        await Store.MarkStaleAsync(ProjectId, _level.Id, expectedMeasuredAt: TagExamples.ReceivedAt.AddSeconds(2));

        var current = await Store.GetAsync(ProjectId, _level.Id);
        Assert.Equal(TagQuality.Stale, current!.Quality);
        Assert.Equal(new ReliableTagValue(TagValue.Float(52.5), TagExamples.ReceivedAt), current.LastReliable);
    }

    [Fact]
    public async Task A_new_good_value_replaces_the_last_reliable_value()
    {
        await Store.ApplyAsync(Level(sequence: 10));
        await Store.ApplyAsync(Unreliable(sequence: 11, null, TagQuality.Bad, receivedAfterSeconds: 1));

        await Store.ApplyAsync(Level(sequence: 12, receivedAfterSeconds: 2));

        Assert.Equal(
            new ReliableTagValue(TagValue.Float(52.5), TagExamples.ReceivedAt.AddSeconds(2)),
            (await Store.GetAsync(ProjectId, _level.Id))!.LastReliable);
    }

    [Fact]
    public async Task A_value_of_another_project_behaves_as_missing()
    {
        await Store.ApplyAsync(Level(sequence: 10));

        await Store.MarkStaleAsync(TagExamples.OtherProjectId, _level.Id, expectedMeasuredAt: TagExamples.ReceivedAt);

        Assert.Null(await Store.GetAsync(TagExamples.OtherProjectId, _level.Id));
        Assert.Equal(TagQuality.Good, (await Store.GetAsync(ProjectId, _level.Id))!.Quality);
    }

    private TagReading Level(long sequence, double receivedAfterSeconds = 0) =>
        TagExamples.Reading(
            _level,
            TagValue.Float(52.5),
            TagQuality.Good,
            sequence,
            simulatedAtSeconds: sequence,
            receivedAt: TagExamples.ReceivedAt.AddSeconds(receivedAfterSeconds));

    private TagReading Unreliable(long sequence, TagValue? value, TagQuality quality, double receivedAfterSeconds) =>
        TagExamples.Reading(
            _level,
            value,
            quality,
            sequence,
            simulatedAtSeconds: sequence,
            receivedAt: TagExamples.ReceivedAt.AddSeconds(receivedAfterSeconds));

    /// <summary>A new message that repeats the measurement of <c>Level(10)</c>, received 20 s later.</summary>
    private TagReading Repeat(long sequence) =>
        TagExamples.Reading(
            _level,
            TagValue.Float(52.5),
            TagQuality.Good,
            sequence,
            simulatedAtSeconds: 10,
            receivedAt: TagExamples.ReceivedAt.AddSeconds(20));
}

using ScadaLattice.Domain.Tags;
using ScadaLattice.Domain.Tags.Quality;
using ScadaLattice.TagTests.Support;

namespace ScadaLattice.TagTests.Quality;

/// <summary>
/// Tests every <see cref="ICurrentTagValueStore"/> must pass. Member 4 inherits this class for the PostgreSQL store.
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

        Assert.True(await Store.MarkStaleAsync(ProjectId, _level.Id, expectedSequence: 10));

        Assert.Equal(new CurrentTagValue(reading, TagQuality.Stale), await Store.GetAsync(ProjectId, _level.Id));
    }

    [Fact]
    public async Task A_value_that_moved_on_is_not_marked_stale()
    {
        await Store.ApplyAsync(Level(sequence: 10));
        await Store.ApplyAsync(Level(sequence: 11));

        Assert.False(await Store.MarkStaleAsync(ProjectId, _level.Id, expectedSequence: 10));
        Assert.Equal(TagQuality.Good, (await Store.GetAsync(ProjectId, _level.Id))!.Quality);
    }

    [Fact]
    public async Task A_new_reading_makes_a_stale_value_fresh_again()
    {
        await Store.ApplyAsync(Level(sequence: 10));
        await Store.MarkStaleAsync(ProjectId, _level.Id, expectedSequence: 10);

        await Store.ApplyAsync(Level(sequence: 11));

        Assert.Equal(TagQuality.Good, (await Store.GetAsync(ProjectId, _level.Id))!.Quality);
    }

    [Fact]
    public async Task A_value_of_another_project_behaves_as_missing()
    {
        await Store.ApplyAsync(Level(sequence: 10));

        Assert.Null(await Store.GetAsync(TagExamples.OtherProjectId, _level.Id));
        Assert.False(await Store.MarkStaleAsync(TagExamples.OtherProjectId, _level.Id, expectedSequence: 10));
    }

    private TagReading Level(long sequence) =>
        TagExamples.Reading(_level, TagValue.Float(52.5), TagQuality.Good, sequence);
}

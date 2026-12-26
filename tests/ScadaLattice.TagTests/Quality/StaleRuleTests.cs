using ScadaLattice.Domain.Tags;
using ScadaLattice.Domain.Tags.Quality;
using ScadaLattice.TagTests.Support;

namespace ScadaLattice.TagTests.Quality;

public sealed class StaleRuleTests
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

    private readonly TagDefinition _level = TagExamples.Level();

    [Fact]
    public void A_value_measured_within_the_limit_is_fresh()
    {
        Assert.False(StaleRule.IsStale(Good(), TagExamples.ReceivedAt.AddSeconds(29), Limit));
    }

    [Fact]
    public void A_value_exactly_at_the_limit_is_still_fresh()
    {
        Assert.False(StaleRule.IsStale(Good(), TagExamples.ReceivedAt.AddSeconds(30), Limit));
    }

    [Fact]
    public void A_value_older_than_the_limit_is_stale()
    {
        Assert.True(StaleRule.IsStale(Good(), TagExamples.ReceivedAt.AddSeconds(31), Limit));
    }

    [Fact]
    public void An_uncertain_value_goes_stale_too()
    {
        var uncertain = CurrentTagValue.Of(TagExamples.Reading(_level, TagValue.Float(52.5), TagQuality.Uncertain));

        Assert.True(StaleRule.IsStale(uncertain, TagExamples.ReceivedAt.AddSeconds(31), Limit));
    }

    [Fact]
    public void A_bad_value_goes_stale_too()
    {
        var bad = CurrentTagValue.Of(TagExamples.Reading(_level, null, TagQuality.Bad));

        Assert.True(StaleRule.IsStale(bad, TagExamples.ReceivedAt.AddSeconds(31), Limit));
    }

    [Fact]
    public void A_stale_value_is_not_stale_again()
    {
        Assert.False(StaleRule.IsStale(Good().AsStale(), TagExamples.ReceivedAt.AddSeconds(31), Limit));
    }

    [Fact]
    public void A_repeat_ages_from_the_first_time_its_measurement_was_received()
    {
        var repeat = Good().Repeat(
            TagExamples.Reading(_level, TagValue.Float(52.5), sequence: 2, receivedAt: TagExamples.ReceivedAt.AddSeconds(30)));

        Assert.True(StaleRule.IsStale(repeat, TagExamples.ReceivedAt.AddSeconds(31), Limit));
    }

    [Fact]
    public void The_first_reading_of_a_tag_is_not_frozen()
    {
        Assert.False(StaleRule.IsFrozen(null, AtSimulationTime(300)));
    }

    [Fact]
    public void A_reading_with_a_newer_reading_time_is_not_frozen()
    {
        Assert.False(StaleRule.IsFrozen(AtSimulationTime(300), AtSimulationTime(301)));
    }

    [Fact]
    public void A_new_message_with_the_same_reading_time_is_frozen()
    {
        Assert.True(StaleRule.IsFrozen(AtSimulationTime(300), AtSimulationTime(300)));
    }

    [Fact]
    public void A_new_message_with_an_older_reading_time_is_frozen()
    {
        Assert.True(StaleRule.IsFrozen(AtSimulationTime(300), AtSimulationTime(250)));
    }

    private CurrentTagValue Good() => CurrentTagValue.Of(TagExamples.Reading(_level, TagValue.Float(52.5)));

    private TagReading AtSimulationTime(double seconds) =>
        TagExamples.Reading(_level, TagValue.Float(52.5), simulatedAtSeconds: seconds);
}

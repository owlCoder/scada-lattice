using ScadaLattice.Domain.Tags;
using ScadaLattice.Domain.Tags.Quality;
using ScadaLattice.TagTests.Support;

namespace ScadaLattice.TagTests.Quality;

public sealed class ReadingOrderRuleTests
{
    private readonly TagDefinition _level = TagExamples.Level();

    [Fact]
    public void The_first_reading_of_a_tag_becomes_current()
    {
        Assert.Equal(ReadingOrderOutcome.Current, ReadingOrderRule.Decide(null, Level(sequence: 1)));
    }

    [Fact]
    public void A_reading_with_a_higher_sequence_becomes_current()
    {
        Assert.Equal(ReadingOrderOutcome.Current, ReadingOrderRule.Decide(Level(sequence: 10), Level(sequence: 11)));
    }

    [Fact]
    public void A_late_reading_with_a_lower_sequence_goes_to_history_only()
    {
        Assert.Equal(ReadingOrderOutcome.HistoryOnly, ReadingOrderRule.Decide(Level(sequence: 11), Level(sequence: 10)));
    }

    [Fact]
    public void The_same_sequence_is_a_duplicate()
    {
        Assert.Equal(ReadingOrderOutcome.Duplicate, ReadingOrderRule.Decide(Level(sequence: 302), Level(sequence: 302)));
    }

    [Fact]
    public void A_newer_bad_reading_becomes_current()
    {
        var bad = TagExamples.Reading(_level, null, TagQuality.Bad, sequence: 11);

        Assert.Equal(ReadingOrderOutcome.Current, ReadingOrderRule.Decide(Level(sequence: 10), bad));
    }

    [Fact]
    public void Readings_of_different_tags_cannot_be_ordered()
    {
        var flow = TagExamples.Reading(TagExamples.Flow(), TagValue.Float(0.05), sequence: 11);

        Assert.Throws<ArgumentException>(() => ReadingOrderRule.Decide(Level(sequence: 10), flow));
    }

    private TagReading Level(long sequence) =>
        TagExamples.Reading(_level, TagValue.Float(52.5), TagQuality.Good, sequence);
}

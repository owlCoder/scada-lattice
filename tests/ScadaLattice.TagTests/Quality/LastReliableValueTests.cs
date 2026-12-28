using ScadaLattice.Domain.Tags;
using ScadaLattice.Domain.Tags.Quality;
using ScadaLattice.TagTests.Support;

namespace ScadaLattice.TagTests.Quality;

/// <summary>SC-S5: an unreliable reading never overwrites the last reliable value silently.</summary>
public sealed class LastReliableValueTests
{
    private readonly TagDefinition _level = TagExamples.Level();

    [Fact]
    public void A_good_value_is_its_own_last_reliable_value()
    {
        var value = CurrentTagValue.Of(Reading(52.5, TagQuality.Good, second: 1));

        Assert.Equal(new ReliableTagValue(TagValue.Float(52.5), At(1)), value.LastReliable);
    }

    [Theory]
    [InlineData(TagQuality.Bad)]
    [InlineData(TagQuality.Uncertain)]
    public void A_tag_that_never_had_a_good_value_has_no_reliable_value(TagQuality quality)
    {
        Assert.Null(CurrentTagValue.Of(Reading(52.5, quality, second: 1)).LastReliable);
    }

    [Fact]
    public void Several_bad_values_in_a_row_keep_the_same_reliable_value()
    {
        var good = CurrentTagValue.Of(Reading(52.5, TagQuality.Good, second: 1));
        var bad = CurrentTagValue.Of(Reading(250, TagQuality.Bad, second: 2), good);
        var worse = CurrentTagValue.Of(Reading(300, TagQuality.Bad, second: 3), bad);

        Assert.Equal(good.LastReliable, worse.LastReliable);
        Assert.Equal(TagQuality.Bad, worse.Quality);
    }

    [Fact]
    public void A_repeat_of_a_stale_value_is_not_reliable()
    {
        var stale = CurrentTagValue.Of(Reading(52.5, TagQuality.Good, second: 1)).AsStale();

        var repeat = stale.Repeat(Reading(60, TagQuality.Good, second: 40));

        Assert.Equal(TagQuality.Stale, repeat.Quality);
        Assert.Equal(new ReliableTagValue(TagValue.Float(52.5), At(1)), repeat.LastReliable);
    }

    private TagReading Reading(double value, TagQuality quality, int second) =>
        TagExamples.Reading(
            _level, TagValue.Float(value), quality, sequence: second, simulatedAtSeconds: second, receivedAt: At(second));

    private static DateTimeOffset At(int second) => TagExamples.ReceivedAt.AddSeconds(second);
}

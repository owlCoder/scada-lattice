using ScadaLattice.Domain.Tags;
using ScadaLattice.Domain.Tags.Quality;
using ScadaLattice.TagTests.Support;

namespace ScadaLattice.TagTests.Quality;

public sealed class CurrentTagValueTests
{
    private readonly TagDefinition _level = TagExamples.Level();

    [Fact]
    public void A_new_measurement_shows_its_own_quality_and_is_measured_when_received()
    {
        var bad = TagExamples.Reading(_level, null, TagQuality.Bad);

        var value = CurrentTagValue.Of(bad);

        Assert.Equal(TagQuality.Bad, value.Quality);
        Assert.Equal(bad.ReceivedAt, value.MeasuredAt);
    }

    [Fact]
    public void A_repeat_keeps_the_time_of_the_measurement()
    {
        var first = CurrentTagValue.Of(Reading(sequence: 1, TagQuality.Good, receivedAfterSeconds: 0));
        var repeat = Reading(sequence: 2, TagQuality.Uncertain, receivedAfterSeconds: 20);

        var value = first.Repeat(repeat);

        Assert.Equal(repeat, value.Reading);
        Assert.Equal(TagQuality.Uncertain, value.Quality);
        Assert.Equal(first.MeasuredAt, value.MeasuredAt);
    }

    [Fact]
    public void A_repeat_of_a_stale_value_stays_stale_whatever_its_quality()
    {
        var stale = CurrentTagValue.Of(Reading(sequence: 1, TagQuality.Good, receivedAfterSeconds: 0)).AsStale();

        var bad = stale.Repeat(Reading(sequence: 2, TagQuality.Bad, 40));
        var good = bad.Repeat(Reading(sequence: 3, TagQuality.Good, 41));

        Assert.Equal(TagQuality.Stale, bad.Quality);
        Assert.Equal(TagQuality.Bad, bad.Reading.Quality);
        Assert.Equal(TagQuality.Stale, good.Quality);
    }

    [Fact]
    public void Stale_keeps_the_reading_and_its_own_quality()
    {
        var bad = TagExamples.Reading(_level, null, TagQuality.Bad);

        var stale = CurrentTagValue.Of(bad).AsStale();

        Assert.Equal(TagQuality.Stale, stale.Quality);
        Assert.Equal(TagQuality.Bad, stale.Reading.Quality);
    }

    private TagReading Reading(long sequence, TagQuality quality, double receivedAfterSeconds) =>
        TagExamples.Reading(
            _level,
            quality == TagQuality.Bad ? null : TagValue.Float(52.5),
            quality,
            sequence,
            simulatedAtSeconds: 0,
            receivedAt: TagExamples.ReceivedAt.AddSeconds(receivedAfterSeconds));
}

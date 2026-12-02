using ScadaLattice.Domain.Tags;
using ScadaLattice.TagTests.Support;

namespace ScadaLattice.TagTests.Domain;

public class TagReadingTests
{
    [Fact]
    public void Create_copies_identity_from_the_tag_and_keeps_both_times()
    {
        var level = TagExamples.Level();

        var reading = TagExamples.SpecificationLevelReading(level);

        Assert.Equal(level.Id, reading.TagId);
        Assert.Equal(level.ProjectId, reading.ProjectId);
        Assert.Equal(TagSourceKind.Simulator, reading.SourceKind);
        Assert.Equal(TagExamples.InstanceA, reading.SourceId);
        Assert.Equal(TagValue.Float(52.5), reading.Value);
        Assert.Equal(TagQuality.Good, reading.Quality);
        Assert.Equal(302, reading.Sequence);
        Assert.Equal(TimeSpan.FromSeconds(302), reading.SimulatedAt);
        Assert.Equal(TagExamples.ReceivedAt, reading.ReceivedAt);
    }

    [Fact]
    public void Create_keeps_the_csv_source_of_the_tag()
    {
        var reading = TagExamples.Reading(TagExamples.Flow(sourceKind: TagSourceKind.Csv), TagValue.Float(0.05));

        Assert.Equal(TagSourceKind.Csv, reading.SourceKind);
        Assert.Equal(TagExamples.CsvDataset, reading.SourceId);
    }

    [Fact]
    public void Create_rejects_a_value_of_another_type()
    {
        var exception = Assert.Throws<TagValueTypeMismatchException>(() =>
            TagExamples.Reading(TagExamples.Level(), TagValue.Boolean(true)));

        Assert.Equal(TagDataType.Float, exception.Expected);
        Assert.Equal(TagDataType.Boolean, exception.Actual);
    }

    [Fact]
    public void Create_does_not_widen_an_integer_to_a_float()
    {
        Assert.Throws<TagValueTypeMismatchException>(() =>
            TagExamples.Reading(TagExamples.Level(), TagValue.Integer(50)));
    }

    [Theory]
    [InlineData(TagQuality.Good)]
    [InlineData(TagQuality.Uncertain)]
    [InlineData(TagQuality.Stale)]
    public void Create_requires_a_value_unless_the_reading_is_bad(TagQuality quality)
    {
        var exception = Assert.Throws<InvalidTagReadingException>(() =>
            TagExamples.Reading(TagExamples.Level(), value: null, quality));

        Assert.Equal(InvalidTagReadingException.ErrorCode, exception.Code);
    }

    [Fact]
    public void Create_allows_a_bad_reading_without_a_value()
    {
        var reading = TagExamples.Reading(TagExamples.Level(), value: null, TagQuality.Bad);

        Assert.Null(reading.Value);
        Assert.Equal(TagQuality.Bad, reading.Quality);
    }

    [Theory]
    [InlineData(TagQuality.Good)]
    [InlineData(TagQuality.Uncertain)]
    [InlineData(TagQuality.Stale)]
    public void Create_rejects_a_value_outside_the_range_unless_the_reading_is_bad(TagQuality quality)
    {
        var level = TagExamples.Level();

        var above = Assert.Throws<InvalidTagReadingException>(() =>
            TagExamples.Reading(level, TagValue.Float(150), quality));
        Assert.Throws<InvalidTagReadingException>(() =>
            TagExamples.Reading(level, TagValue.Float(-0.5), quality));

        Assert.Equal(InvalidTagReadingException.ErrorCode, above.Code);
    }

    [Fact]
    public void Create_accepts_a_bad_reading_outside_the_range()
    {
        var reading = TagExamples.Reading(TagExamples.Level(), TagValue.Float(150), TagQuality.Bad);

        Assert.Equal(TagValue.Float(150), reading.Value);
        Assert.Equal(TagQuality.Bad, reading.Quality);
    }

    [Fact]
    public void Create_accepts_both_bounds_of_the_range()
    {
        Assert.Equal(TagValue.Float(0), TagExamples.Reading(TagExamples.Level(), TagValue.Float(0)).Value);
        Assert.Equal(TagValue.Float(100), TagExamples.Reading(TagExamples.Level(), TagValue.Float(100)).Value);
    }

    [Fact]
    public void Create_checks_an_integer_range_exactly()
    {
        const long Limit = 9_007_199_254_740_992;
        var counter = TagDefinition.Create(
            Guid.NewGuid(), TagExamples.ProjectId, TagSourceKind.Simulator, TagExamples.InstanceA,
            "pump.starts", TagDataType.Integer, TagAccess.Read, max: TagValue.Integer(Limit));

        Assert.Equal(TagValue.Integer(Limit), TagExamples.Reading(counter, TagValue.Integer(Limit)).Value);
        Assert.Throws<InvalidTagReadingException>(() => TagExamples.Reading(counter, TagValue.Integer(Limit + 1)));
    }

    [Fact]
    public void Create_rejects_a_negative_sequence_or_simulation_time()
    {
        Assert.Throws<InvalidTagReadingException>(() =>
            TagExamples.Reading(TagExamples.Level(), TagValue.Float(1), sequence: -1));
        Assert.Throws<InvalidTagReadingException>(() =>
            TagExamples.Reading(TagExamples.Level(), TagValue.Float(1), simulatedAtSeconds: -0.5));
    }

    [Fact]
    public void Create_requires_a_utc_receive_time()
    {
        var local = new DateTimeOffset(2026, 10, 8, 14, 0, 0, TimeSpan.FromHours(2));

        Assert.Throws<InvalidTagReadingException>(() =>
            TagExamples.Reading(TagExamples.Level(), TagValue.Float(1), receivedAt: local));
    }

    [Fact]
    public void Create_rejects_an_unknown_quality_and_a_missing_tag()
    {
        Assert.Throws<InvalidTagReadingException>(() =>
            TagExamples.Reading(TagExamples.Level(), TagValue.Float(1), (TagQuality)99));
        Assert.Throws<ArgumentNullException>(() =>
            TagReading.Create(null!, TagValue.Float(1), TagQuality.Good, 1, TimeSpan.Zero, TagExamples.ReceivedAt));
    }

    [Fact]
    public void Readings_with_the_same_content_are_equal()
    {
        var level = TagExamples.Level();

        Assert.Equal(TagExamples.SpecificationLevelReading(level), TagExamples.SpecificationLevelReading(level));
        Assert.NotEqual(
            TagExamples.Reading(level, TagValue.Float(1), sequence: 1),
            TagExamples.Reading(level, TagValue.Float(1), sequence: 2));
    }
}

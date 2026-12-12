using ScadaLattice.Domain.Tags;
using ScadaLattice.Domain.Tags.Quality;
using ScadaLattice.TagTests.Support;

namespace ScadaLattice.TagTests.Quality;

public sealed class CurrentTagValueTests
{
    [Fact]
    public void A_current_value_shows_the_quality_of_its_reading_or_stale()
    {
        var bad = TagExamples.Reading(TagExamples.Level(), null, TagQuality.Bad);

        Assert.Equal(TagQuality.Bad, new CurrentTagValue(bad, TagQuality.Bad).Quality);
        Assert.Equal(TagQuality.Stale, new CurrentTagValue(bad, TagQuality.Stale).Quality);
    }

    [Fact]
    public void A_bad_reading_cannot_be_shown_as_good()
    {
        var bad = TagExamples.Reading(TagExamples.Level(), null, TagQuality.Bad);

        Assert.Throws<InvalidTagReadingException>(() => new CurrentTagValue(bad, TagQuality.Good));
    }
}

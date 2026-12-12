namespace ScadaLattice.Domain.Tags.Quality;

/// <summary>
/// The current value of one tag: the reading that won the ordering rule, and the quality to show for it.
/// <see cref="Quality"/> is the reading's own quality, or <see cref="TagQuality.Stale"/> once the value is too old.
/// Any other quality is rejected, so an unreliable reading can never be shown as valid (4.3).
/// </summary>
public sealed record CurrentTagValue
{
    public CurrentTagValue(TagReading reading, TagQuality quality)
    {
        ArgumentNullException.ThrowIfNull(reading);
        if (quality != reading.Quality && quality != TagQuality.Stale)
        {
            throw new InvalidTagReadingException("A current value shows the quality of its reading or STALE.");
        }

        Reading = reading;
        Quality = quality;
    }

    public TagReading Reading { get; }

    public TagQuality Quality { get; }
}

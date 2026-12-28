namespace ScadaLattice.Domain.Tags.Quality;

/// <summary>
/// The current value of one tag: the reading that won the ordering rule (4.3), the quality to show for it,
/// and when its measurement was first received. Created only through <see cref="Of"/>, <see cref="Repeat"/>
/// and <see cref="AsStale"/>, so the quality is always the reading's own or <see cref="TagQuality.Stale"/>.
/// </summary>
public sealed record CurrentTagValue
{
    private CurrentTagValue(TagReading reading, TagQuality quality, DateTimeOffset measuredAt)
    {
        Reading = reading;
        Quality = quality;
        MeasuredAt = measuredAt;
    }

    public TagReading Reading { get; }

    public TagQuality Quality { get; }

    /// <summary>
    /// Real UTC time at which the platform first received this measurement. A repeat of it
    /// (<see cref="StaleRule.IsFrozen"/>) does not move it, so a frozen sensor ages like a silent one.
    /// </summary>
    public DateTimeOffset MeasuredAt { get; }

    /// <summary>A new measurement, with its own quality.</summary>
    public static CurrentTagValue Of(TagReading reading)
    {
        ArgumentNullException.ThrowIfNull(reading);
        return new CurrentTagValue(reading, reading.Quality, reading.ReceivedAt);
    }

    /// <summary>
    /// A new message that repeats the measurement of this value: it keeps <see cref="MeasuredAt"/>,
    /// and a value that is already stale stays stale, whatever the quality of the repeat.
    /// </summary>
    public CurrentTagValue Repeat(TagReading reading)
    {
        ArgumentNullException.ThrowIfNull(reading);
        var quality = Quality == TagQuality.Stale ? TagQuality.Stale : reading.Quality;
        return new CurrentTagValue(reading, quality, MeasuredAt);
    }

    /// <summary>The same value, shown as stale. The reading, with its own quality, is kept.</summary>
    public CurrentTagValue AsStale() => new(Reading, TagQuality.Stale, MeasuredAt);
}

namespace ScadaLattice.Domain.Tags.Quality;

/// <summary>
/// The current value of one tag: the reading that won the ordering rule (4.3), the quality to show for it,
/// and when its measurement was first received. Created only through <see cref="Of"/>, <see cref="Repeat"/>
/// and <see cref="AsStale"/>, so the quality is always the reading's own or <see cref="TagQuality.Stale"/>.
/// </summary>
public sealed record CurrentTagValue
{
    private CurrentTagValue(
        TagReading reading, TagQuality quality, DateTimeOffset measuredAt, ReliableTagValue? lastReliable)
    {
        Reading = reading;
        Quality = quality;
        MeasuredAt = measuredAt;
        LastReliable = quality == TagQuality.Good ? new ReliableTagValue(reading.Value!, measuredAt) : lastReliable;
    }

    public TagReading Reading { get; }

    public TagQuality Quality { get; }

    /// <summary>
    /// Real UTC time at which the platform first received this measurement. A repeat of it
    /// (<see cref="StaleRule.IsFrozen"/>) does not move it, so a frozen sensor ages like a silent one.
    /// </summary>
    public DateTimeOffset MeasuredAt { get; }

    /// <summary>
    /// The last GOOD value, or null when there was none. A BAD or UNCERTAIN reading is shown at once, but it does not
    /// overwrite this value (SC-S5). While the quality is GOOD, it is the current value itself.
    /// </summary>
    public ReliableTagValue? LastReliable { get; }

    /// <summary>A new measurement, with its own quality.</summary>
    /// <param name="reading">The new measurement.</param>
    /// <param name="previous">The value it replaces, whose last reliable value is kept, or null for the first one.</param>
    public static CurrentTagValue Of(TagReading reading, CurrentTagValue? previous = null)
    {
        ArgumentNullException.ThrowIfNull(reading);
        return new CurrentTagValue(reading, reading.Quality, reading.ReceivedAt, previous?.LastReliable);
    }

    /// <summary>
    /// A new message that repeats the measurement of this value: it keeps <see cref="MeasuredAt"/>,
    /// and a value that is already stale stays stale, whatever the quality of the repeat.
    /// </summary>
    public CurrentTagValue Repeat(TagReading reading)
    {
        ArgumentNullException.ThrowIfNull(reading);
        var quality = Quality == TagQuality.Stale ? TagQuality.Stale : reading.Quality;
        return new CurrentTagValue(reading, quality, MeasuredAt, LastReliable);
    }

    /// <summary>The same value, shown as stale. The reading, with its own quality, is kept.</summary>
    public CurrentTagValue AsStale() => new(Reading, TagQuality.Stale, MeasuredAt, LastReliable);
}

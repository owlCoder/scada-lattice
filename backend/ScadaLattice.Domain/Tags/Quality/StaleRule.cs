namespace ScadaLattice.Domain.Tags.Quality;

/// <summary>When a current value is stale (specification 6.2: <c>if reading_age &gt; freshness_limit: quality = "STALE"</c>).</summary>
public static class StaleRule
{
    /// <summary>
    /// More real time than the limit has passed since the measurement was received: the source went silent
    /// (SC-S2, AT-SC-07) or the sensor kept repeating it (<see cref="IsFrozen"/>). Any quality goes stale;
    /// a BAD reading stays BAD in <see cref="CurrentTagValue.Reading"/>. A stale value is not stale again.
    /// </summary>
    public static bool IsStale(CurrentTagValue value, DateTimeOffset now, TimeSpan freshnessLimit)
    {
        ArgumentNullException.ThrowIfNull(value);
        return value.Quality != TagQuality.Stale && now - value.MeasuredAt > freshnessLimit;
    }

    /// <summary>
    /// A new message (higher sequence) whose reading time did not move past the previous reading of the same tag
    /// repeats the old measurement (6.3, SC-10), so the measurement keeps its age. Such a repeat is not stale yet:
    /// rows of a dataset can share a timestamp. It becomes stale only if its time does not move for longer
    /// than the limit. Only the same tag is compared, so a tag that is sent rarely is never judged by a faster one.
    /// </summary>
    /// <param name="current">The current reading of the tag, or null when it has none.</param>
    /// <param name="incoming">A reading that wins the ordering rule against <paramref name="current"/>.</param>
    public static bool IsFrozen(TagReading? current, TagReading incoming)
    {
        ArgumentNullException.ThrowIfNull(incoming);
        return current is not null && incoming.SimulatedAt <= current.SimulatedAt;
    }
}

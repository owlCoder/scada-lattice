namespace ScadaLattice.Domain.Tags.Quality;

/// <summary>
/// Ordering rule (specification 4.3): a reading with a lower sequence may be kept in history,
/// but it never replaces a newer current value.
/// </summary>
public static class ReadingOrderRule
{
    /// <param name="current">The current reading of the tag, or null when it has none yet.</param>
    /// <param name="incoming">A reading accepted by telemetry intake.</param>
    /// <exception cref="ArgumentException">The readings belong to different tags.</exception>
    public static ReadingOrderOutcome Decide(TagReading? current, TagReading incoming)
    {
        ArgumentNullException.ThrowIfNull(incoming);

        if (current is null)
        {
            return ReadingOrderOutcome.Current;
        }

        if (current.TagId != incoming.TagId)
        {
            throw new ArgumentException("Readings of different tags cannot be ordered.", nameof(incoming));
        }

        if (incoming.Sequence > current.Sequence)
        {
            return ReadingOrderOutcome.Current;
        }

        return incoming.Sequence < current.Sequence ? ReadingOrderOutcome.HistoryOnly : ReadingOrderOutcome.Duplicate;
    }
}

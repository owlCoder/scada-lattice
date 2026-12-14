namespace ScadaLattice.Domain.Datasets;

/// <summary>
/// The part of a dataset a replay plays, by the timestamps of its rows. Both bounds are inclusive and UTC;
/// a row outside them is not replayed. <see cref="From"/> is the <c>t0</c> of the replay formula.
/// </summary>
public sealed record ReplaySegment
{
    private ReplaySegment(DateTimeOffset from, DateTimeOffset to)
    {
        From = from;
        To = to;
    }

    public DateTimeOffset From { get; }

    public DateTimeOffset To { get; }

    /// <exception cref="ArgumentException">A bound is not UTC, or the segment ends before it begins.</exception>
    public static ReplaySegment Create(DateTimeOffset from, DateTimeOffset to)
    {
        RequireUtc(from, nameof(from));
        RequireUtc(to, nameof(to));

        if (to < from)
        {
            throw new ArgumentException("A segment cannot end before it begins.", nameof(to));
        }

        return new ReplaySegment(from, to);
    }

    /// <summary>The whole of a dataset, from its first row to its last.</summary>
    public static ReplaySegment WholeOf(Dataset dataset)
    {
        ArgumentNullException.ThrowIfNull(dataset);

        return Create(dataset.FirstTimestamp, dataset.LastTimestamp);
    }

    public bool Contains(DateTimeOffset timestamp)
    {
        return timestamp >= From && timestamp <= To;
    }

    private static void RequireUtc(DateTimeOffset value, string parameterName)
    {
        if (value.Offset != TimeSpan.Zero)
        {
            throw new ArgumentException("A segment bound is UTC, with offset +00:00.", parameterName);
        }
    }
}

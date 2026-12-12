namespace ScadaLattice.Domain.Datasets;

/// <summary>
/// Turns real time into dataset time and back: <c>t = t0 + s · (τ − τ0)</c>, where <c>t0</c> is the start of the
/// segment, <c>τ0</c> the moment the replay started and <c>s</c> the speed factor.
/// </summary>
/// <remarks>
/// The arithmetic is done on ticks, in whole numbers. Nothing here is computed through <see cref="double"/>, because
/// two replays of one segment must produce the same readings down to the tick, not merely close ones.
/// </remarks>
public static class ReplayClock
{
    /// <summary>
    /// The dataset time a replay has reached at <paramref name="nowUtc"/>. Before the replay started it is the
    /// start of the segment, so a clock that is behind cannot make the replay skip rows.
    /// </summary>
    public static DateTimeOffset DatasetTimeAt(
        ReplaySegment segment,
        ReplaySpeed speed,
        DateTimeOffset startedAtUtc,
        DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(segment);
        ArgumentNullException.ThrowIfNull(speed);

        long elapsedTicks = nowUtc.UtcTicks - startedAtUtc.UtcTicks;
        if (elapsedTicks <= 0)
        {
            return segment.From;
        }

        return segment.From.AddTicks(elapsedTicks * speed.Factor);
    }

    /// <summary>
    /// The real moment at which the row of <paramref name="rowTimestamp"/> comes due. The inverse of
    /// <see cref="DatasetTimeAt"/>: a row whose dataset time has been reached is due, every other row waits.
    /// </summary>
    /// <remarks>
    /// Ticks that do not divide by the speed factor are rounded up, never down: a row is due at the first real
    /// moment at which the replay has truly reached it. Rounding down would let a row out one tick early, and
    /// the two directions of the formula would stop agreeing.
    /// </remarks>
    public static DateTimeOffset DueAt(
        ReplaySegment segment,
        ReplaySpeed speed,
        DateTimeOffset startedAtUtc,
        DateTimeOffset rowTimestamp)
    {
        ArgumentNullException.ThrowIfNull(segment);
        ArgumentNullException.ThrowIfNull(speed);

        long datasetTicks = rowTimestamp.UtcTicks - segment.From.UtcTicks;
        if (datasetTicks <= 0)
        {
            return startedAtUtc;
        }

        long realTicks = (datasetTicks + speed.Factor - 1) / speed.Factor;

        return startedAtUtc.AddTicks(realTicks);
    }

    /// <summary>
    /// The simulation time of a row: how far it is from the start of the segment. This is what a reading carries
    /// as its simulated time, while the real moment of sending is its received time.
    /// </summary>
    public static TimeSpan SimulatedAt(ReplaySegment segment, DateTimeOffset rowTimestamp)
    {
        ArgumentNullException.ThrowIfNull(segment);

        return rowTimestamp - segment.From;
    }
}

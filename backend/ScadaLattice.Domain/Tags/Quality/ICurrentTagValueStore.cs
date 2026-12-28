namespace ScadaLattice.Domain.Tags.Quality;

/// <summary>
/// Port for the current value of tags, one per tag. The durable implementation must pass
/// <c>CurrentTagValueStoreContractTests</c>.
/// </summary>
public interface ICurrentTagValueStore
{
    /// <summary>The current value of the tag, or null. A tag of another project behaves as missing.</summary>
    Task<CurrentTagValue?> GetAsync(Guid projectId, Guid tagId, CancellationToken cancellationToken = default);

    /// <summary>Every current value, for the background stale check.</summary>
    Task<IReadOnlyList<CurrentTagValue>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Applies <see cref="ReadingOrderRule"/> and stores the reading if it becomes current, in one atomic step,
    /// so an older reading never overwrites a newer one, even when both arrive at the same time.
    /// A repeat of the previous measurement (<see cref="StaleRule.IsFrozen"/>) is stored with
    /// <see cref="CurrentTagValue.Repeat"/>, so it keeps its age. Telemetry intake calls this for every accepted reading.
    /// </summary>
    Task<ReadingOrderOutcome> ApplyAsync(TagReading reading, CancellationToken cancellationToken = default);

    /// <summary>
    /// Marks the value stale, but only if it still holds the measurement of <paramref name="expectedMeasuredAt"/>.
    /// A new measurement that arrived in the meantime is never marked stale, while a repeat of the old one is,
    /// so a frozen sensor that sends faster than one check cannot escape STALE.
    /// </summary>
    Task MarkStaleAsync(
        Guid projectId, Guid tagId, DateTimeOffset expectedMeasuredAt, CancellationToken cancellationToken = default);
}

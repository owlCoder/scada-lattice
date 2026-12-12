namespace ScadaLattice.Domain.Tags.Quality;

/// <summary>
/// Port for the current value of tags, one per tag. Member 3 reads and changes current values through it;
/// member 4 owns the durable implementation, which must pass <c>CurrentTagValueStoreContractTests</c>.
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
    /// </summary>
    Task<ReadingOrderOutcome> ApplyAsync(TagReading reading, CancellationToken cancellationToken = default);

    /// <summary>
    /// Marks the value stale, but only if its sequence is still <paramref name="expectedSequence"/>,
    /// so a reading that arrived in the meantime is never marked stale. Returns true if the value changed.
    /// </summary>
    Task<bool> MarkStaleAsync(Guid projectId, Guid tagId, long expectedSequence, CancellationToken cancellationToken = default);
}

using ScadaLattice.Domain.Tags;

namespace ScadaLattice.Application.Tags.Storage;

/// <summary>
/// Port through which SC-04 hands every accepted reading to the signal history. Only SC-07 stores history;
/// its adapter forwards the reading to its own intake queue.
/// </summary>
public interface ITagReadingHistory
{
    /// <summary>
    /// Takes over one reading. Late and repeated readings are passed on too, so the history ignores a reading
    /// it already has. A reading that cannot be taken over is reported with an exception, never dropped silently.
    /// It is called concurrently, for different tags of one step.
    /// </summary>
    Task AppendAsync(TagReading reading, CancellationToken cancellationToken = default);
}

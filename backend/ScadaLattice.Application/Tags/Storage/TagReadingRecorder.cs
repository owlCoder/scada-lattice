using ScadaLattice.Domain.Tags;
using ScadaLattice.Domain.Tags.Quality;

namespace ScadaLattice.Application.Tags.Storage;

/// <summary>
/// What happens to a reading after telemetry intake accepts it: it goes to the history (SC-07) and then to the
/// current value of its tag. Every telemetry source uses this one path, so no reading skips either of them.
/// </summary>
public sealed class TagReadingRecorder
{
    // Enough to hide the network wait, and far below the number of connections the database allows.
    private const int MaxParallelReadings = 8;

    private readonly ITagReadingHistory _history;
    private readonly ICurrentTagValueStore _currentValues;

    public TagReadingRecorder(ITagReadingHistory history, ICurrentTagValueStore currentValues)
    {
        _history = history ?? throw new ArgumentNullException(nameof(history));
        _currentValues = currentValues ?? throw new ArgumentNullException(nameof(currentValues));
    }

    /// <summary>
    /// Records one accepted reading and returns what it did to the current value. The history goes first: when it
    /// fails, the current value is unchanged, so the platform never shows a value that history did not take over.
    /// Recording the same reading again after a failure is safe.
    /// </summary>
    public async Task<ReadingOrderOutcome> RecordAsync(
        TagReading reading,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(reading);
        await _history.AppendAsync(reading, cancellationToken).ConfigureAwait(false);
        return await _currentValues.ApplyAsync(reading, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Records the accepted readings of one simulation step, one per tag. Different tags do not depend on each other,
    /// so several are recorded at the same time; one by one, the network wait alone would exceed NF-SC-02.
    /// When one fails the call fails, and recording the whole step again is safe.
    /// </summary>
    public Task RecordStepAsync(IReadOnlyCollection<TagReading> readings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(readings);
        return Parallel.ForEachAsync(
            readings,
            new ParallelOptions { MaxDegreeOfParallelism = MaxParallelReadings, CancellationToken = cancellationToken },
            async (reading, token) => await RecordAsync(reading, token).ConfigureAwait(false));
    }
}

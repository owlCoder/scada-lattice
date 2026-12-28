using Microsoft.Extensions.Logging;
using ScadaLattice.Application.Tags.Telemetry;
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
    private readonly StepSequenceTracker _sequences;
    private readonly ILogger<TagReadingRecorder> _logger;

    public TagReadingRecorder(
        ITagReadingHistory history,
        ICurrentTagValueStore currentValues,
        StepSequenceTracker sequences,
        ILogger<TagReadingRecorder> logger)
    {
        _history = history ?? throw new ArgumentNullException(nameof(history));
        _currentValues = currentValues ?? throw new ArgumentNullException(nameof(currentValues));
        _sequences = sequences ?? throw new ArgumentNullException(nameof(sequences));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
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
    /// Records what intake returned for one simulation step: the accepted readings are stored and the rejected ones are
    /// logged, so a wrong type or an unknown tag never disappears without a trace. One log entry per step, because
    /// a broken source repeats the same mistake every second. A jump in the sequence is logged too, because it means
    /// that messages were lost on the way.
    /// </summary>
    public Task RecordStepAsync(
        IReadOnlyCollection<TelemetryIntakeResult> results,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(results);
        LogMissingSteps(results);
        var rejections = results.Where(result => !result.IsAccepted).Select(result => result.Rejection!).ToList();
        if (rejections.Count > 0)
        {
            _logger.LogWarning(
                "{Rejected} of {Total} readings from source {SourceId} at sequence {Sequence} were rejected: {Reasons}.",
                rejections.Count,
                results.Count,
                rejections[0].SourceId,
                rejections[0].Sequence,
                string.Join(", ", rejections.Select(rejection => $"{rejection.TagKey ?? rejection.Field} {rejection.Code}")));
        }

        return RecordStepAsync(
            results.Where(result => result.IsAccepted).Select(result => result.Reading!).ToList(), cancellationToken);
    }

    /// <summary>
    /// Records the accepted readings of one simulation step, one per tag. Different tags do not depend on each other,
    /// so several are recorded at the same time; one by one, the network wait alone would exceed NF-SC-02.
    /// Late readings are logged. When one fails the call fails, and recording the whole step again is safe.
    /// </summary>
    public async Task RecordStepAsync(
        IReadOnlyCollection<TagReading> readings,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(readings);
        var late = 0;
        await Parallel.ForEachAsync(
            readings,
            new ParallelOptions { MaxDegreeOfParallelism = MaxParallelReadings, CancellationToken = cancellationToken },
            async (reading, token) =>
            {
                if (await RecordAsync(reading, token).ConfigureAwait(false) == ReadingOrderOutcome.HistoryOnly)
                {
                    Interlocked.Increment(ref late);
                }
            }).ConfigureAwait(false);

        if (late > 0)
        {
            var first = readings.First();
            _logger.LogWarning(
                "{Late} of {Total} readings from source {SourceId} at sequence {Sequence} are older than the current value and went to history only.",
                late,
                readings.Count,
                first.SourceId,
                first.Sequence);
        }
    }

    private void LogMissingSteps(IReadOnlyCollection<TelemetryIntakeResult> results)
    {
        // Every result of a step has the same source and sequence. A rejected step has arrived too, so it is not missing.
        var first = results.FirstOrDefault();
        var sourceId = first?.Reading?.SourceId ?? first?.Rejection?.SourceId;
        var sequence = first?.Reading?.Sequence ?? first?.Rejection?.Sequence;
        if (sourceId is null || sequence is null)
        {
            return;
        }

        var missing = _sequences.CountMissing(sourceId.Value, sequence.Value);
        if (missing > 0)
        {
            _logger.LogWarning(
                "{Missing} steps from source {SourceId} are missing before sequence {Sequence}.",
                missing,
                sourceId,
                sequence);
        }
    }
}

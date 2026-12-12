using ScadaLattice.Domain.Tags;
using ScadaLattice.Domain.Tags.Quality;

namespace ScadaLattice.Infrastructure.CurrentTagValues;

/// <summary>
/// Current values in memory, until the durable store of member 4 exists.
/// One lock around every operation makes the check and the write atomic.
/// </summary>
public sealed class InMemoryCurrentTagValueStore : ICurrentTagValueStore
{
    private readonly object _gate = new();
    private readonly Dictionary<Guid, CurrentTagValue> _values = new();

    public Task<CurrentTagValue?> GetAsync(Guid projectId, Guid tagId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            var found = _values.TryGetValue(tagId, out var value) && value.Reading.ProjectId == projectId;
            return Task.FromResult(found ? value : null);
        }
    }

    public Task<IReadOnlyList<CurrentTagValue>> ListAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            return Task.FromResult<IReadOnlyList<CurrentTagValue>>(_values.Values.ToList());
        }
    }

    public Task<ReadingOrderOutcome> ApplyAsync(TagReading reading, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(reading);
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            _values.TryGetValue(reading.TagId, out var current);
            var outcome = ReadingOrderRule.Decide(current?.Reading, reading);
            if (outcome == ReadingOrderOutcome.Current)
            {
                _values[reading.TagId] = new CurrentTagValue(reading, reading.Quality);
            }

            return Task.FromResult(outcome);
        }
    }

    public Task<bool> MarkStaleAsync(
        Guid projectId,
        Guid tagId,
        long expectedSequence,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            if (!_values.TryGetValue(tagId, out var current)
                || current.Reading.ProjectId != projectId
                || current.Reading.Sequence != expectedSequence
                || current.Quality == TagQuality.Stale)
            {
                return Task.FromResult(false);
            }

            _values[tagId] = new CurrentTagValue(current.Reading, TagQuality.Stale);
            return Task.FromResult(true);
        }
    }
}

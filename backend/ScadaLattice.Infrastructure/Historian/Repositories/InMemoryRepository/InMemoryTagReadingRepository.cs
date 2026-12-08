using ScadaLattice.Application.Historian;
using ScadaLattice.Application.Historian.Enums;
using ScadaLattice.Application.Historian.Interfaces;
using ScadaLattice.Application.Historian.Records;
using ScadaLattice.Domain.Tags;
using System.Collections.Concurrent;

namespace ScadaLattice.Infrastructure.Historian.Repositories.InMemoryRepository;

public sealed class InMemoryTagReadingRepository : ITagReadingRepository
{
    private readonly ConcurrentDictionary<(Guid TagId, long Sequence), TagReading> _store = new();

    public Task AddRangeAsync(IReadOnlyList<TagReading> readings, CancellationToken cancellationToken = default)
    {
        foreach (var reading in readings)
        {
            cancellationToken.ThrowIfCancellationRequested();
            // TryAdd omogucava da duplirana poruka sa istim (TagId, Sequence) bude ignorisana (idempotentnost)
            _store.TryAdd((reading.TagId, reading.Sequence), reading);
        }

        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<TagReading>> QueryRawAsync(HistoryQuery query, CancellationToken cancellationToken = default)
    {
        var filtered = FilterReadings(query)
            .OrderBy(r => query.TimeField == HistoryTimeField.SimulatedAt ? r.SimulatedAt.Ticks : r.ReceivedAt.UtcTicks)
            .ThenBy(r => r.Sequence)
            .Take(query.Limit)
            .ToList();

        return Task.FromResult<IReadOnlyList<TagReading>>(filtered);
    }

    public Task<IReadOnlyList<AggregatedReading>> QueryAggregatedAsync(HistoryQuery query, CancellationToken cancellationToken = default)
    {
        if (query.BucketSize is null || query.BucketSize <= TimeSpan.Zero)
            throw new ArgumentException("BucketSize must be positive for aggregated queries.", nameof(query));

        var bucketTicks = query.BucketSize.Value.Ticks;
        var filtered = FilterReadings(query);

        var grouped = filtered
            .GroupBy(r =>
            {
                var ticks = query.TimeField == HistoryTimeField.SimulatedAt
                    ? r.SimulatedAt.Ticks
                    : r.ReceivedAt.UtcTicks;
                return (r.TagId, BucketIndex: ticks / bucketTicks);
            })
            .Select(g =>
            {
                var numericValues = g
                    .Where(r => r.Value is not null && r.Value.DataType != TagDataType.Boolean)
                    .Select(r => r.Value!.DataType == TagDataType.Float ? r.Value.AsFloat() : r.Value.AsInteger())
                    .ToList();

                double? aggValue = numericValues.Count == 0
                    ? null
                    : query.Aggregation switch
                    {
                        AggregationFunction.Avg => numericValues.Average(),
                        AggregationFunction.Min => numericValues.Min(),
                        AggregationFunction.Max => numericValues.Max(),
                        AggregationFunction.Count => numericValues.Count,
                        _ => numericValues.Last()
                    };

                var startTicks = g.Key.BucketIndex * bucketTicks;

                return new AggregatedReading(
                    TagId: g.Key.TagId,
                    BucketStartUtc: query.TimeField == HistoryTimeField.ReceivedAt ? new DateTimeOffset(startTicks, TimeSpan.Zero) : null,
                    BucketStartSimulated: query.TimeField == HistoryTimeField.SimulatedAt ? TimeSpan.FromTicks(startTicks) : null,
                    Value: aggValue,
                    SampleCount: g.Count(),
                    HasBadOrStale: g.Any(r => r.Quality is TagQuality.Bad or TagQuality.Stale));
            })
            .OrderBy(a => a.BucketStartSimulated ?? (object?)a.BucketStartUtc)
            .ToList();

        return Task.FromResult<IReadOnlyList<AggregatedReading>>(grouped);
    }

    private IEnumerable<TagReading> FilterReadings(HistoryQuery query)
    {
        var tagSet = query.TagIds.ToHashSet();

        return _store.Values.Where(r =>
            r.ProjectId == query.ProjectId &&
            (tagSet.Count == 0 || tagSet.Contains(r.TagId)) &&
            (query.SourceId is null || r.SourceId == query.SourceId) &&
            (query.ReceivedFrom is null || r.ReceivedAt >= query.ReceivedFrom) &&
            (query.ReceivedTo is null || r.ReceivedAt <= query.ReceivedTo) &&
            (query.SimulatedFrom is null || r.SimulatedAt >= query.SimulatedFrom) &&
            (query.SimulatedTo is null || r.SimulatedAt <= query.SimulatedTo));
    }
}
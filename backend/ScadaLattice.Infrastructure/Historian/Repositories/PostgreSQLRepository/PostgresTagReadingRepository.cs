using Microsoft.EntityFrameworkCore;
using ScadaLattice.Application.Historian;
using ScadaLattice.Application.Historian.Enums;
using ScadaLattice.Application.Historian.Interfaces;
using ScadaLattice.Application.Historian.Records;
using ScadaLattice.Domain.Tags;
using ScadaLattice.Infrastructure.Historian.Persistence;

namespace ScadaLattice.Infrastructure.Historian.Repositories;

public sealed class PostgresTagReadingRepository(HistorianDbContext dbContext) : ITagReadingRepository
{
    public async Task AddRangeAsync(IReadOnlyList<TagReading> readings, CancellationToken cancellationToken = default)
    {
        if (readings.Count == 0) return;

        // Deduplikacija unutar samog batch-a
        var distinctBatch = readings
            .GroupBy(r => (r.TagId, r.Sequence))
            .Select(g => g.First())
            .ToList();

        var tagIds = distinctBatch.Select(r => r.TagId).Distinct().ToList();
        var sequences = distinctBatch.Select(r => r.Sequence).Distinct().ToList();

        // Provera već postojećih ključeva u bazi da duplikat ne sruši ceo batch
        var existingPairs = await dbContext.TagReadings
            .AsNoTracking()
            .Where(r => tagIds.Contains(r.TagId) && sequences.Contains(r.Sequence))
            .Select(r => new { r.TagId, r.Sequence })
            .ToListAsync(cancellationToken);

        var existingSet = existingPairs.Select(x => (x.TagId, x.Sequence)).ToHashSet();

        var newRecords = distinctBatch
            .Where(r => !existingSet.Contains((r.TagId, r.Sequence)))
            .Select(TagReadingRecord.FromDomain)
            .ToList();

        if (newRecords.Count == 0) return;

        await dbContext.TagReadings.AddRangeAsync(newRecords, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<TagReading>> QueryRawAsync(HistoryQuery query, CancellationToken cancellationToken = default)
    {
        var q = ApplyFilters(dbContext.TagReadings.AsNoTracking(), query);

        q = query.TimeField == HistoryTimeField.SimulatedAt
            ? q.OrderBy(r => r.SimulatedAtSeconds).ThenBy(r => r.Sequence)
            : q.OrderBy(r => r.ReceivedAt).ThenBy(r => r.Sequence);

        var records = await q.Take(query.Limit).ToListAsync(cancellationToken);
        return records.Select(r => r.ToDomain()).ToList();
    }

    public async Task<IReadOnlyList<AggregatedReading>> QueryAggregatedAsync(HistoryQuery query, CancellationToken cancellationToken = default)
    {
        if (query.BucketSize is null || query.BucketSize <= TimeSpan.Zero)
            throw new ArgumentException("BucketSize must be positive for aggregated queries.", nameof(query));

        var bucketSeconds = query.BucketSize.Value.TotalSeconds;
        var baseQuery = ApplyFilters(dbContext.TagReadings.AsNoTracking(), query);

        // Grupisanje direktno u PostgreSQL-u po bucket-u
        var grouped = await baseQuery
            .Select(r => new
            {
                r.TagId,
                BucketIndex = query.TimeField == HistoryTimeField.SimulatedAt
                    ? (long)Math.Floor(r.SimulatedAtSeconds / bucketSeconds)
                    : (long)Math.Floor((r.ReceivedAt - DateTimeOffset.UnixEpoch).TotalSeconds / bucketSeconds),
                NumericVal = r.FloatValue ?? (double?)r.IntegerValue,
                IsBadOrStale = r.Quality == TagQuality.Bad || r.Quality == TagQuality.Stale
            })
            .GroupBy(x => new { x.TagId, x.BucketIndex })
            .Select(g => new
            {
                g.Key.TagId,
                g.Key.BucketIndex,
                Avg = g.Average(x => x.NumericVal),
                Min = g.Min(x => x.NumericVal),
                Max = g.Max(x => x.NumericVal),
                Count = g.LongCount(),
                HasBadOrStale = g.Any(x => x.IsBadOrStale)
            })
            .OrderBy(x => x.BucketIndex)
            .ToListAsync(cancellationToken);

        return grouped.Select(g =>
        {
            var startSeconds = g.BucketIndex * bucketSeconds;
            double? val = query.Aggregation switch
            {
                AggregationFunction.Avg => g.Avg,
                AggregationFunction.Min => g.Min,
                AggregationFunction.Max => g.Max,
                AggregationFunction.Count => g.Count,
                _ => g.Avg
            };

            return new AggregatedReading(
                TagId: g.TagId,
                BucketStartUtc: query.TimeField == HistoryTimeField.ReceivedAt ? DateTimeOffset.UnixEpoch.AddSeconds(startSeconds) : null,
                BucketStartSimulated: query.TimeField == HistoryTimeField.SimulatedAt ? TimeSpan.FromSeconds(startSeconds) : null,
                Value: val,
                SampleCount: g.Count,
                HasBadOrStale: g.HasBadOrStale);
        }).ToList();
    }

    private static IQueryable<TagReadingRecord> ApplyFilters(IQueryable<TagReadingRecord> source, HistoryQuery query)
    {
        var q = source.Where(r => r.ProjectId == query.ProjectId);

        if (query.TagIds.Count > 0)
            q = q.Where(r => query.TagIds.Contains(r.TagId));

        if (query.SourceId.HasValue)
            q = q.Where(r => r.SourceId == query.SourceId.Value);

        if (query.ReceivedFrom.HasValue)
            q = q.Where(r => r.ReceivedAt >= query.ReceivedFrom.Value);

        if (query.ReceivedTo.HasValue)
            q = q.Where(r => r.ReceivedAt <= query.ReceivedTo.Value);

        if (query.SimulatedFrom.HasValue)
            q = q.Where(r => r.SimulatedAtSeconds >= query.SimulatedFrom.Value.TotalSeconds);

        if (query.SimulatedTo.HasValue)
            q = q.Where(r => r.SimulatedAtSeconds <= query.SimulatedTo.Value.TotalSeconds);

        return q;
    }
}
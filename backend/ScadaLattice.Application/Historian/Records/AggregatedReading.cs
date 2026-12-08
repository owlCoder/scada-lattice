namespace ScadaLattice.Application.Historian.Records
{
    public sealed record AggregatedReading(
        Guid TagId,
        DateTimeOffset? BucketStartUtc,
        TimeSpan? BucketStartSimulated,
        double? Value,
        long SampleCount,
        bool HasBadOrStale);
}

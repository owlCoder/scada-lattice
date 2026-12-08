
using ScadaLattice.Application.Historian.Enums;

namespace ScadaLattice.Application.Historian.Records
{
    public sealed record HistoryQuery(
        Guid ProjectId,
        IReadOnlyList<Guid> TagIds,
        Guid? SourceId = null,
        DateTimeOffset? ReceivedFrom = null,
        DateTimeOffset? ReceivedTo = null,
        TimeSpan? SimulatedFrom = null,
        TimeSpan? SimulatedTo = null,
        HistoryTimeField TimeField = HistoryTimeField.SimulatedAt,
        AggregationFunction Aggregation = AggregationFunction.Raw,
        TimeSpan? BucketSize = null,
        int Limit = 10_000);
}

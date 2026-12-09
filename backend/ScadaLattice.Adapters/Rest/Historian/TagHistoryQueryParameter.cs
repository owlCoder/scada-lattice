using Microsoft.AspNetCore.Mvc;
using ScadaLattice.Application.Historian.Enums;
using ScadaLattice.Application.Historian.Queries;

namespace ScadaLattice.Adapters.Rest.Historian;

/// <summary>
/// Query string of GET /api/v1/tags/history and its CSV export. Example:
/// <c>?projectId=…&amp;instanceId=…&amp;tagId=…&amp;tagId=…&amp;receivedFrom=2026-12-08T12:00:00Z&amp;aggregation=avg&amp;bucketSeconds=10</c>.
/// Simulation times are seconds (<c>simulatedAtSeconds</c>); receive times are ISO 8601 timestamps.
/// </summary>
public sealed class TagHistoryQueryParameters
{
    [FromQuery(Name = "projectId")]
    public Guid? ProjectId { get; set; }

    [FromQuery(Name = "instanceId")]
    public Guid? InstanceId { get; set; }

    /// <summary>Repeat for several tags. Omit for every tag of the project or instance.</summary>
    [FromQuery(Name = "tagId")]
    public List<Guid> TagIds { get; set; } = new();

    /// <summary><c>simulatedAt</c> (default) or <c>receivedAt</c>: ordering and bucketing time.</summary>
    [FromQuery(Name = "timeField")]
    public HistoryTimeField TimeField { get; set; } = HistoryTimeField.SimulatedAt;

    [FromQuery(Name = "receivedFrom")]
    public DateTimeOffset? ReceivedFrom { get; set; }

    [FromQuery(Name = "receivedTo")]
    public DateTimeOffset? ReceivedTo { get; set; }

    [FromQuery(Name = "simulatedFromSeconds")]
    public double? SimulatedFromSeconds { get; set; }

    [FromQuery(Name = "simulatedToSeconds")]
    public double? SimulatedToSeconds { get; set; }

    /// <summary><c>raw</c> (default), <c>avg</c>, <c>min</c>, <c>max</c> or <c>count</c>.</summary>
    [FromQuery(Name = "aggregation")]
    public AggregationFunction Aggregation { get; set; } = AggregationFunction.Raw;

    /// <summary>Bucket size in seconds; required for every aggregation except raw.</summary>
    [FromQuery(Name = "bucketSeconds")]
    public double? BucketSeconds { get; set; }

    [FromQuery(Name = "limit")]
    public int? Limit { get; set; }

    public TagHistoryRequest ToRequest()
    {
        if (ProjectId is not { } projectId)
        {
            throw new InvalidHistoryQueryException("projectId", "Project identifier is required.");
        }

        return new TagHistoryRequest(
            ProjectId: projectId,
            InstanceId: InstanceId,
            TagIds: TagIds.AsReadOnly(),
            TimeField: TimeField,
            ReceivedFrom: ReceivedFrom?.ToUniversalTime(),
            ReceivedTo: ReceivedTo?.ToUniversalTime(),
            SimulatedFrom: Seconds(SimulatedFromSeconds, "simulatedFromSeconds"),
            SimulatedTo: Seconds(SimulatedToSeconds, "simulatedToSeconds"),
            Aggregation: Aggregation,
            BucketSize: Seconds(BucketSeconds, "bucketSeconds"),
            Limit: Limit);
    }

    private static TimeSpan? Seconds(double? seconds, string field)
    {
        if (seconds is not { } value)
        {
            return null;
        }

        // TimeSpan holds about 29 000 years; anything outside is a client error, not an overflow.
        if (!double.IsFinite(value) || Math.Abs(value) > TimeSpan.MaxValue.TotalSeconds / 2)
        {
            throw new InvalidHistoryQueryException(field, "Value must be a finite number of seconds.");
        }

        return TimeSpan.FromSeconds(value);
    }
}

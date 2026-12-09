namespace ScadaLattice.Adapters.Rest.Historian;

/// <summary>
/// Successful response body for GET /api/v1/tags/history.
/// <see cref="Readings"/> is filled for the raw aggregation, <see cref="Buckets"/> for avg, min, max and count.
/// <see cref="Truncated"/> is true when more raw readings matched than <see cref="Limit"/>.
/// </summary>
public sealed record TagHistoryResponse(
    Guid ProjectId,
    Guid? InstanceId,
    string TimeField,
    string Aggregation,
    int Limit,
    bool Truncated,
    IReadOnlyList<TagHistoryTagResponse> Tags,
    IReadOnlyList<TagHistoryReadingResponse> Readings,
    IReadOnlyList<TagHistoryBucketResponse> Buckets);

/// <summary>
/// One requested tag; DataType uses float, integer or boolean, and SourceKind uses simulator or csv.
/// </summary>
public sealed record TagHistoryTagResponse(
    Guid TagId,
    string Key,
    string DataType,
    string? Unit,
    string SourceKind,
    Guid SourceId);

/// <summary>
/// One raw reading (SC-07). Value is a number, true/false, or null for a BAD reading without value.
/// Quality uses GOOD, UNCERTAIN, BAD or STALE. Simulation time and UTC receive time are separate fields.
/// </summary>
public sealed record TagHistoryReadingResponse(
    Guid TagId,
    string Key,
    object? Value,
    string Quality,
    long Sequence,
    double SimulatedAtSeconds,
    DateTimeOffset ReceivedAt,
    string SourceKind,
    Guid SourceId);

/// <summary>
/// One aggregation bucket. Exactly one of the two start fields is set, depending on the time field.
/// HasBadOrStale marks a bucket that contains unreliable readings.
/// </summary>
public sealed record TagHistoryBucketResponse(
    Guid TagId,
    string Key,
    double? BucketStartSimulatedSeconds,
    DateTimeOffset? BucketStartUtc,
    double? Value,
    long SampleCount,
    bool HasBadOrStale);
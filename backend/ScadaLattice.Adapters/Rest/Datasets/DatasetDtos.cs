namespace ScadaLattice.Adapters.Rest.Datasets;

/// <summary>Form of <c>POST /api/v1/datasets/import</c>, sent as <c>multipart/form-data</c>.</summary>
public sealed class ImportDatasetForm
{
    /// <summary>Project that will own the dataset.</summary>
    public Guid ProjectId { get; set; }

    /// <summary>The CSV file. It is stored read-only and never changed.</summary>
    public IFormFile? File { get; set; }

    /// <summary>The column mapping as JSON, in the format of <c>contracts/dataset-mapping/mapping.schema.json</c>.</summary>
    public string? Mapping { get; set; }
}

public sealed record ImportDatasetResponse(Guid DatasetId, int ProjectConfigVersion, ImportReportResponse Report);

/// <param name="ValidRowCount">Rows that were imported.</param>
/// <param name="SkippedRowCount">Rows that were skipped; a row with several issues is counted once.</param>
/// <param name="RowIssues">Why each skipped row was skipped.</param>
/// <param name="MappingWarnings">Warnings of the mapping, for example a column that is not mapped.</param>
/// <param name="Sha256">SHA-256 of the stored file, as lowercase hex.</param>
public sealed record ImportReportResponse(
    int ValidRowCount,
    int SkippedRowCount,
    IReadOnlyList<RowIssueResponse> RowIssues,
    IReadOnlyList<MappingIssueResponse> MappingWarnings,
    string Sha256);

/// <param name="Kind">For example <c>INVALID_TIMESTAMP</c> or <c>MISSING_VALUE</c>.</param>
public sealed record RowIssueResponse(long RowNumber, string? Column, string Kind, string Message);

public sealed record MappingIssueResponse(string Code, string? Column, string? Field, string Message);

/// <param name="Role"><c>value</c>, <c>timestamp</c> or <c>label</c>.</param>
/// <param name="Type"><c>float</c>, <c>integer</c> or <c>boolean</c>; only for a value column.</param>
public sealed record ColumnMappingResponse(
    string Column,
    string Role,
    string? TagKey,
    string? Type,
    string? Unit,
    double? Min,
    double? Max);

public sealed record DatasetResponse(
    Guid DatasetId,
    Guid ProjectId,
    string FileName,
    string Sha256,
    long SizeBytes,
    string TimestampColumn,
    IReadOnlyList<string> Columns,
    IReadOnlyList<ColumnMappingResponse> Mappings,
    int RowCount,
    DateTimeOffset FirstTimestamp,
    DateTimeOffset LastTimestamp,
    DateTimeOffset ImportedAt);

public sealed record ListDatasetsResponse(IReadOnlyList<DatasetResponse> Datasets);

/// <summary>Body of <c>POST /api/v1/datasets/{datasetId}/replay/start</c>.</summary>
/// <param name="ProjectId">Project that owns the dataset.</param>
/// <param name="Speed">1, 10 or 60 times real time; 1 when left out.</param>
/// <param name="From">First row time to play, UTC; the first row of the dataset when left out.</param>
/// <param name="To">Last row time to play, UTC; the last row of the dataset when left out.</param>
/// <param name="StaleAfterSeconds">
/// When set, a tag that no row has refreshed for longer than this is sent once more with quality STALE.
/// </param>
public sealed record StartReplayRequest(
    Guid ProjectId,
    int? Speed,
    DateTimeOffset? From,
    DateTimeOffset? To,
    double? StaleAfterSeconds);

/// <param name="State"><c>READY</c>, <c>RUNNING</c>, <c>PAUSED</c>, <c>STOPPED</c> or <c>FINISHED</c>.</param>
/// <param name="CursorRow">The number of the last row that was published, or 0 before the first one.</param>
/// <param name="LatestReadings">The last reading of each tag of the dataset, ordered by tag key.</param>
public sealed record ReplayStatusResponse(
    Guid DatasetId,
    string State,
    int Speed,
    DateTimeOffset From,
    DateTimeOffset To,
    long CursorRow,
    IReadOnlyList<ReplayReadingResponse> LatestReadings);

/// <param name="Value">A number or a boolean; null only for a BAD reading.</param>
/// <param name="Quality"><c>GOOD</c>, <c>UNCERTAIN</c>, <c>BAD</c> or <c>STALE</c>.</param>
/// <param name="Sequence">The row number the reading came from.</param>
/// <param name="SimulatedAtSeconds">Simulation time: seconds from the start of the segment.</param>
public sealed record ReplayReadingResponse(
    string TagKey,
    Guid TagId,
    object? Value,
    string Quality,
    long Sequence,
    double SimulatedAtSeconds,
    DateTimeOffset ReceivedAt);
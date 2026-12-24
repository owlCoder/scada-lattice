using ScadaLattice.Application.Datasets;
using ScadaLattice.Domain.Datasets;
using ScadaLattice.Domain.Tags;

namespace ScadaLattice.Adapters.Rest.Datasets;

/// <summary>Turns datasets, reports and replays into the JSON of the dataset API (SC-11).</summary>
public static class DatasetResponseMapper
{
    public static ImportDatasetResponse ToResponse(ImportDatasetResult result) =>
        new(
            result.DatasetId,
            result.ConfigVersion,
            new ImportReportResponse(
                result.Report.ValidRowCount,
                result.Report.SkippedRowCount,
                result.Report.RowIssues.Select(ToResponse).ToArray(),
                result.Report.MappingWarnings.Select(ToResponse).ToArray(),
                result.Report.Sha256));

    public static DatasetResponse ToResponse(Dataset dataset) =>
        new(
            dataset.Id,
            dataset.ProjectId,
            dataset.FileName,
            dataset.Sha256,
            dataset.SizeBytes,
            dataset.TimestampColumn,
            dataset.Columns,
            dataset.Mappings.Select(ToResponse).ToArray(),
            dataset.RowCount,
            dataset.FirstTimestamp,
            dataset.LastTimestamp,
            dataset.ImportedAt);

    public static ReplayStatusResponse ToResponse(DatasetReplayStatus status) =>
        new(
            status.DatasetId,
            Token(status.State),
            status.Speed.Factor,
            status.Segment.From,
            status.Segment.To,
            status.CursorRow,
            status.LatestReadings.Select(ToResponse).ToArray());

    public static RowIssueResponse ToResponse(RowIssue issue) =>
        new(issue.RowNumber, issue.Column, Token(issue.Kind), issue.Message);

    public static MappingIssueResponse ToResponse(MappingIssue issue) =>
        new(issue.Code, issue.Column, issue.Field, issue.Message);

    public static string Token(ReplayState state) => state switch
    {
        ReplayState.Ready => "READY",
        ReplayState.Running => "RUNNING",
        ReplayState.Paused => "PAUSED",
        ReplayState.Stopped => "STOPPED",
        ReplayState.Finished => "FINISHED",
        _ => throw new InvalidOperationException("Unknown replay state.")
    };

    private static ReplayReadingResponse ToResponse(DatasetTagReading reading) =>
        new(
            reading.TagKey,
            reading.Reading.TagId,
            Value(reading.Reading.Value),
            Token(reading.Reading.Quality),
            reading.Reading.Sequence,
            reading.Reading.SimulatedAt.TotalSeconds,
            reading.Reading.ReceivedAt);

    private static ColumnMappingResponse ToResponse(ColumnMapping mapping) =>
        new(
            mapping.Column,
            Token(mapping.Role),
            mapping.TagKey,
            mapping.DataType is { } type ? Token(type) : null,
            mapping.Unit,
            Number(mapping.Min),
            Number(mapping.Max));

    private static string Token(ColumnRole role) => role switch
    {
        ColumnRole.Value => "value",
        ColumnRole.Timestamp => "timestamp",
        ColumnRole.Label => "label",
        _ => throw new InvalidOperationException("Unknown column role.")
    };

    private static string Token(TagDataType type) => type switch
    {
        TagDataType.Float => "float",
        TagDataType.Integer => "integer",
        TagDataType.Boolean => "boolean",
        _ => throw new InvalidOperationException("Unknown tag data type.")
    };

    private static string Token(TagQuality quality) => quality switch
    {
        TagQuality.Good => "GOOD",
        TagQuality.Uncertain => "UNCERTAIN",
        TagQuality.Bad => "BAD",
        TagQuality.Stale => "STALE",
        _ => throw new InvalidOperationException("Unknown reading quality.")
    };

    private static string Token(RowIssueKind kind) => kind switch
    {
        RowIssueKind.InvalidTimestamp => "INVALID_TIMESTAMP",
        RowIssueKind.OutOfOrder => "OUT_OF_ORDER",
        RowIssueKind.ColumnCountMismatch => "COLUMN_COUNT_MISMATCH",
        RowIssueKind.MissingValue => "MISSING_VALUE",
        RowIssueKind.InvalidValue => "INVALID_VALUE",
        RowIssueKind.OutOfRange => "OUT_OF_RANGE",
        RowIssueKind.UnknownColumn => "UNKNOWN_COLUMN",
        _ => throw new InvalidOperationException("Unknown row issue.")
    };

    private static object? Value(TagValue? value)
    {
        if (value is null)
        {
            return null;
        }

        return value.DataType switch
        {
            TagDataType.Float => value.AsFloat(),
            TagDataType.Integer => value.AsInteger(),
            TagDataType.Boolean => value.AsBoolean(),
            _ => throw new InvalidOperationException("Unknown tag data type.")
        };
    }

    private static double? Number(TagValue? value)
    {
        if (value is null)
        {
            return null;
        }

        return value.DataType switch
        {
            TagDataType.Float => value.AsFloat(),
            TagDataType.Integer => value.AsInteger(),
            _ => null
        };
    }
}
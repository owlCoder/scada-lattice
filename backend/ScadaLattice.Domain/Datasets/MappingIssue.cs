namespace ScadaLattice.Domain.Datasets;

public enum MappingIssueSeverity
{
    Warning,
    Error
}

// Message never contains values from the file.
public sealed record MappingIssue(
    MappingIssueSeverity Severity,
    string Code,
    string? Column,
    string? Field,
    string Message);

public static class MappingIssueCodes
{
    public const string UnmappedColumn = "UNMAPPED_COLUMN";
    public const string MappedColumnMissing = "MAPPED_COLUMN_MISSING";
    public const string AmbiguousColumn = "AMBIGUOUS_COLUMN";
    public const string DuplicateColumnMapping = "DUPLICATE_COLUMN_MAPPING";
    public const string DuplicateTagKey = "DUPLICATE_TAG_KEY";
    public const string TimestampColumnRequired = "TIMESTAMP_COLUMN_REQUIRED";
    public const string ValueColumnRequired = "VALUE_COLUMN_REQUIRED";
    public const string ColumnCannotBeTag = "COLUMN_CANNOT_BE_TAG";
    public const string InvalidColumnMapping = "INVALID_COLUMN_MAPPING";
    public const string InvalidColumnName = "INVALID_COLUMN_NAME";
}
namespace ScadaLattice.Domain.Datasets;

/// <summary>What is wrong with a row or a cell of an imported dataset.</summary>
public enum RowIssueKind
{
    InvalidTimestamp,
    OutOfOrder,
    ColumnCountMismatch,
    MissingValue,
    InvalidValue,
    OutOfRange,
    UnknownColumn
}

/// <summary>
/// A problem found while reading or mapping a dataset. <see cref="Column"/> is null when the
/// problem concerns the whole row, for example an invalid timestamp.
/// </summary>
public sealed record RowIssue(
    long RowNumber,
    string? Column,
    RowIssueKind Kind,
    string Message);
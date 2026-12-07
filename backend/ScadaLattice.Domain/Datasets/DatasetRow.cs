namespace ScadaLattice.Domain.Datasets;

/// <summary>
/// One valid row of an imported dataset (SC-11): its line number in the file, its UTC timestamp
/// and the raw text of every cell by column name. A row whose timestamp cannot be read is never a
/// <see cref="DatasetRow"/>; it is reported as a <see cref="RowIssue"/> instead.
/// </summary>
public sealed record DatasetRow(
    long RowNumber,
    DateTimeOffset Timestamp,
    IReadOnlyDictionary<string, string> Cells);
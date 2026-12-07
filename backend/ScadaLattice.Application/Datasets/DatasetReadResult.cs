using ScadaLattice.Domain.Datasets;

namespace ScadaLattice.Application.Datasets;

/// <summary>
/// Result of reading a dataset file (SC-11): the column names in file order, the rows that can be used and the
/// rows that cannot, each with its reason. A row appears either in <see cref="Rows"/> or in <see cref="Issues"/>.
/// </summary>
public sealed record DatasetReadResult(
    IReadOnlyList<string> Columns,
    IReadOnlyList<DatasetRow> Rows,
    IReadOnlyList<RowIssue> Issues);
using ScadaLattice.Domain.Datasets;

namespace ScadaLattice.Application.Datasets;

/// <summary>What an import found in the file (SC-11).</summary>
/// <param name="ValidRowCount">Rows that were imported.</param>
/// <param name="SkippedRowCount">Rows that were skipped; a row with several issues is counted once.</param>
/// <param name="RowIssues">Why each skipped row was skipped, with its row number.</param>
/// <param name="MappingWarnings">Warnings from the column mapping, for example columns that are not mapped.</param>
/// <param name="Sha256">SHA-256 of the stored file, as lowercase hex.</param>
public sealed record ImportDatasetReport(
    int ValidRowCount,
    int SkippedRowCount,
    IReadOnlyList<RowIssue> RowIssues,
    IReadOnlyList<MappingIssue> MappingWarnings,
    string Sha256);

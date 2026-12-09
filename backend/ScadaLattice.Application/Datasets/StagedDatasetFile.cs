namespace ScadaLattice.Application.Datasets;

/// <summary>
/// A dataset file written to temporary storage during an import (SC-11). It becomes a stored dataset file only
/// when the import commits it; until then it can be discarded without a trace.
/// </summary>
/// <param name="DatasetId">The dataset the file belongs to.</param>
/// <param name="Sha256">SHA-256 of the file content, as lowercase hex.</param>
/// <param name="SizeBytes">Size of the file in bytes.</param>
public sealed record StagedDatasetFile(Guid DatasetId, string Sha256, long SizeBytes);

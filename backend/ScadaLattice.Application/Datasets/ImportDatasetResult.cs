namespace ScadaLattice.Application.Datasets;

/// <summary>The outcome of a successful import (SC-11).</summary>
/// <param name="DatasetId">The id of the new dataset.</param>
/// <param name="ConfigVersion">The configuration version of the project after the import.</param>
/// <param name="Report">What the import found in the file.</param>
public sealed record ImportDatasetResult(Guid DatasetId, int ConfigVersion, ImportDatasetReport Report);

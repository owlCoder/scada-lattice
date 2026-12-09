using ScadaLattice.Domain.Datasets;

namespace ScadaLattice.Application.Datasets;

/// <summary>Imports a CSV file as a dataset of a project (SC-11).</summary>
/// <param name="ProjectId">The project the dataset belongs to.</param>
/// <param name="FileName">The name of the file as the user uploaded it.</param>
/// <param name="Content">The file content; it is only read.</param>
/// <param name="Mappings">How the columns of the file map to tags; exactly one column holds the timestamp.</param>
/// <param name="RequestedBy">The user who imports the dataset.</param>
public sealed record ImportDatasetCommand(
    Guid ProjectId,
    string FileName,
    Stream Content,
    IReadOnlyList<ColumnMapping> Mappings,
    string RequestedBy);

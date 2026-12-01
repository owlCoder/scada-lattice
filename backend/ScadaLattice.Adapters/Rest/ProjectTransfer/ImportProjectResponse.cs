namespace ScadaLattice.Adapters.Rest.ProjectTransfer;

/// <summary>
/// Successful response body for POST /api/v1/projects/import.
/// </summary>
public sealed record ImportProjectResponse(Guid ProjectId, int ConfigVersion)
{
    /// <summary>
    /// Result of the operation: a new project was created from the file.
    /// </summary>
    public string Status => "CREATED";
}

namespace ScadaLattice.Adapters.Rest.Projects;

/// <summary>
/// Successful response body for POST /api/v1/projects/{id}/copy.
/// </summary>
public sealed record CopyProjectResponse(Guid ProjectId, int ConfigVersion)
{
    /// <summary>
    /// Result of the copy operation, independent of the destination project's persisted status.
    /// </summary>
    public string Status => "COPIED";
}

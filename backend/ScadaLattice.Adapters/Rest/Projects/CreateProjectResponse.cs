namespace ScadaLattice.Adapters.Rest.Projects;

/// <summary>
/// Successful response body for POST /api/v1/projects.
/// </summary>
public sealed record CreateProjectResponse(Guid ProjectId, int ConfigVersion)
{
    /// <summary>
    /// Result of the create operation, independent of the project's persisted status.
    /// </summary>
    public string Status => "CREATED";
}

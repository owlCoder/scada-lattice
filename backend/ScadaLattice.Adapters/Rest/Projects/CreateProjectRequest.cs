namespace ScadaLattice.Adapters.Rest.Projects;

/// <summary>
/// Request body for POST /api/v1/projects.
/// </summary>
public sealed record CreateProjectRequest
{
    /// <summary>
    /// Requested project name. Missing and invalid names are validated by the domain.
    /// </summary>
    public string? Name { get; init; }
}

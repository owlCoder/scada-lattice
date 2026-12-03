namespace ScadaLattice.Adapters.Rest.Projects;

/// <summary>
/// Request body for POST /api/v1/projects/{id}/copy.
/// </summary>
public sealed record CopyProjectRequest
{
    /// <summary>
    /// Requested name of the destination project; validated by the domain.
    /// </summary>
    public string? Name { get; init; }
}

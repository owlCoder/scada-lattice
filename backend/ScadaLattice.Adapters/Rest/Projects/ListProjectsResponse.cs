namespace ScadaLattice.Adapters.Rest.Projects;

/// <summary>
/// Successful response body for GET /api/v1/projects.
/// Contains only projects visible to the caller, or an empty collection.
/// </summary>
public sealed record ListProjectsResponse(IReadOnlyList<ProjectSummaryResponse> Projects);

/// <summary>
/// Project-list item without configuration history or other projects' metadata.
/// </summary>
public sealed record ProjectSummaryResponse(
    Guid ProjectId,
    string Name,
    int ConfigVersion,
    string Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

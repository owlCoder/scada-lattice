namespace ScadaLattice.Adapters.Rest.Projects;

/// <summary>
/// Successful response body for GET /api/v1/projects/{id}.
/// </summary>
public sealed record GetProjectResponse(
    Guid ProjectId,
    string Name,
    int ConfigVersion,
    string Status,
    string OwnerId,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    IReadOnlyList<ProjectConfigVersionResponse> Versions);

/// <summary>
/// One history entry; Reason uses CREATED, IMPORTED, COPIED, or CONFIG_CHANGED.
/// </summary>
public sealed record ProjectConfigVersionResponse(
    int Version,
    string ChangedBy,
    DateTimeOffset OccurredAt,
    string Reason);

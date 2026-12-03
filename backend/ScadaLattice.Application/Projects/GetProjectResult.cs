using ScadaLattice.Domain.Project;

namespace ScadaLattice.Application.Projects;

/// <summary>
/// Project details returned after the caller's read permission has been checked.
/// </summary>
public sealed record GetProjectResult(
    Guid ProjectId,
    string Name,
    int ConfigVersion,
    ProjectStatus Status,
    string OwnerId,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    IReadOnlyList<ProjectConfigVersionResult> Versions);

/// <summary>
/// One configuration-history entry, detached from the domain aggregate.
/// </summary>
public sealed record ProjectConfigVersionResult(
    int Version,
    string ChangedBy,
    DateTimeOffset OccurredAt,
    ProjectConfigChangeReason Reason);

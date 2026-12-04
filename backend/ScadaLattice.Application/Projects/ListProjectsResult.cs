using ScadaLattice.Domain.Project;

namespace ScadaLattice.Application.Projects;

/// <summary>
/// Project summaries returned after filtering by the caller's read permissions.
/// </summary>
public sealed record ListProjectsResult(IReadOnlyList<ProjectSummaryResult> Projects);

/// <summary>
/// Summary used by the project list; configuration history is available through GetProject.
/// </summary>
public sealed record ProjectSummaryResult(
    Guid ProjectId,
    string Name,
    int ConfigVersion,
    ProjectStatus Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

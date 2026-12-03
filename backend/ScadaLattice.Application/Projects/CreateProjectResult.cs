namespace ScadaLattice.Application.Projects;

/// <summary>
/// Identity and configuration version of the successfully created project.
/// </summary>
public sealed record CreateProjectResult(Guid ProjectId, int ConfigVersion);

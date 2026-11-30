namespace ScadaLattice.Application.Projects;

/// <summary>
/// Identity and configuration version of the newly created project copy.
/// </summary>
public sealed record CopyProjectResult(Guid ProjectId, int ConfigVersion);

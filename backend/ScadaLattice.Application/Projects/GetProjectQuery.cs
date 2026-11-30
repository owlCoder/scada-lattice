namespace ScadaLattice.Application.Projects;

/// <summary>
/// Input to the get-project use case, independent of the transport.
/// </summary>
/// <param name="ProjectId">Identifier of the project requested by the caller.</param>
public sealed record GetProjectQuery(Guid ProjectId);

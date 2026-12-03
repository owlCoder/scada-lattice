namespace ScadaLattice.Application.Simulators;

/// <summary>
/// Request to register a simulator instance in a project (specification chapter 7,
/// <c>POST /api/v1/simulators/instances</c>).
/// </summary>
/// <param name="ProjectId">Project that will own the instance.</param>
/// <param name="DefinitionId">Which simulator to instantiate, for example <c>tank-model</c>.</param>
/// <param name="Name">Readable name, unique in the project.</param>
/// <param name="Parameters">A value for every parameter the manifest declares.</param>
/// <param name="SchemaVersion">Schema version the caller was written against.</param>
/// <param name="RequestedBy">Authenticated user id. It must come from the security context, never from the request body.</param>
public sealed record RegisterInstanceCommand(
    Guid ProjectId,
    string? DefinitionId,
    string? Name,
    IReadOnlyDictionary<string, double>? Parameters,
    string? SchemaVersion,
    string RequestedBy);

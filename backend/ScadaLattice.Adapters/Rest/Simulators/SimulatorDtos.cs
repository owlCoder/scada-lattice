namespace ScadaLattice.Adapters.Rest.Simulators;

/// <summary>Body of <c>POST /api/v1/simulators/instances</c> (specification chapter 7).</summary>
/// <param name="ProjectId">Project that will own the instance.</param>
/// <param name="DefinitionId">Simulator to instantiate, for example <c>tank-model</c>.</param>
/// <param name="Name">Readable name, unique in the project, for example <c>tank-01</c>.</param>
/// <param name="Parameters">A value for every parameter the simulator manifest declares.</param>
/// <param name="SchemaVersion">Must be <c>1.0</c>.</param>
public sealed record RegisterInstanceRequest(
    Guid ProjectId,
    string? DefinitionId,
    string? Name,
    IReadOnlyDictionary<string, double>? Parameters,
    string? SchemaVersion);

public sealed record RegisterInstanceResponse(
    Guid InstanceId,
    string State,
    int StateVersion,
    int ProjectConfigVersion,
    IReadOnlyList<TagResponse> Tags);

public sealed record InstanceResponse(
    Guid InstanceId,
    Guid ProjectId,
    string DefinitionId,
    string Name,
    string State,
    int StateVersion,
    IReadOnlyDictionary<string, double> Parameters);

public sealed record ListInstancesResponse(IReadOnlyList<InstanceResponse> Instances);

public sealed record RemoveInstanceResponse(Guid InstanceId, int ProjectConfigVersion, int RemovedTagCount);

public sealed record SimulatorDefinitionResponse(
    string DefinitionId,
    string Name,
    string SchemaVersion,
    IReadOnlyDictionary<string, double> Parameters,
    IReadOnlyList<TagResponse> Tags,
    IReadOnlyList<CommandResponse> Commands);

public sealed record ListDefinitionsResponse(IReadOnlyList<SimulatorDefinitionResponse> Definitions);

/// <param name="Type"><c>float</c>, <c>integer</c> or <c>boolean</c>.</param>
/// <param name="Access"><c>read</c> or <c>readwrite</c>.</param>
public sealed record TagResponse(string Id, string Type, string Access, string? Unit, double? Min, double? Max);

/// <param name="Args">Argument name and its type token.</param>
public sealed record CommandResponse(string Id, IReadOnlyDictionary<string, string> Args);
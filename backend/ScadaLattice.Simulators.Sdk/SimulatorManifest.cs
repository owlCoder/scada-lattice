namespace ScadaLattice.Simulators.Sdk;

/// <summary>
/// Describes one simulator model: its parameters with default values, its tags and its commands.
/// The physical calculation is not part of the manifest.
/// </summary>
public sealed record SimulatorManifest(
    string SchemaVersion,
    string DefinitionId,
    string Name,
    IReadOnlyDictionary<string, double> Parameters,
    IReadOnlyList<TagDescriptor> Tags,
    IReadOnlyList<CommandDescriptor> Commands);
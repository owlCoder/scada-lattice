namespace ScadaLattice.Simulators.Sdk;

/// <summary>One command a simulator model accepts, with the type of each argument.</summary>
public sealed record CommandDescriptor(
    string Id,
    IReadOnlyDictionary<string, SimulatorValueType> Args);
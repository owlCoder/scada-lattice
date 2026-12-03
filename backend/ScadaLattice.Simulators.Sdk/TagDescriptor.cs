namespace ScadaLattice.Simulators.Sdk;

/// <summary>One signal of a simulator model, as declared in its manifest.</summary>
public sealed record TagDescriptor(
    string Id,
    SimulatorValueType Type,
    SimulatorTagAccess Access,
    string? Unit = null,
    double? Min = null,
    double? Max = null);
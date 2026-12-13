namespace ScadaLattice.Simulators.Sdk;

/// <summary>The value of one tag after a simulation step.</summary>
public sealed record TagSample(string TagId, SimulatorValue Value);
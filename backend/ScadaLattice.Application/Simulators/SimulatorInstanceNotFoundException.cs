namespace ScadaLattice.Application.Simulators;

/// <summary>
/// Indicates that a simulator instance is not available
/// within the caller's project scope.
/// </summary>
public sealed class SimulatorInstanceNotFoundException : Exception
{
    public SimulatorInstanceNotFoundException()
        : base("Simulator instance was not found.")
    {
    }
}

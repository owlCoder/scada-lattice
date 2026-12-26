namespace ScadaLattice.Simulators.Sdk;

/// <summary>
/// One kind of simulator, for example a tank. It describes itself through a manifest and creates
/// independent model instances. A new kind of simulator is a new implementation of this interface.
/// </summary>
public interface ISimulatorModelFactory
{
    SimulatorManifest Manifest { get; }

    /// <summary>Creates a new instance in its initial state from parameters already checked against the manifest.</summary>
    ISimulatorModel Create(IReadOnlyDictionary<string, double> parameters);
}
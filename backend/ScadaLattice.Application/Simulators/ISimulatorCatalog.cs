using ScadaLattice.Simulators.Sdk;

namespace ScadaLattice.Application.Simulators;

/// <summary>
/// The kinds of simulator the platform can register. The catalog is the extension point: a new simulator
/// appears here by registering its factory, without any change to the use cases (ARH-03).
/// </summary>
public interface ISimulatorCatalog
{
    /// <summary>Manifests of all available simulators, ordered by definition id.</summary>
    IReadOnlyList<SimulatorManifest> List();

    /// <summary>The factory for a definition id, or null when no such simulator is available.</summary>
    ISimulatorModelFactory? Find(string? definitionId);
}

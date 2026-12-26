using ScadaLattice.Simulators.Sdk;

namespace ScadaLattice.Application.Simulators;

/// <summary>Catalog over the simulator factories handed to it. Definition ids are case-sensitive.</summary>
public sealed class SimulatorCatalog : ISimulatorCatalog
{
    private readonly Dictionary<string, ISimulatorModelFactory> _factories = new(StringComparer.Ordinal);

    public SimulatorCatalog(IEnumerable<ISimulatorModelFactory> factories)
    {
        ArgumentNullException.ThrowIfNull(factories);

        foreach (var factory in factories)
        {
            var definitionId = factory.Manifest.DefinitionId;
            if (!_factories.TryAdd(definitionId, factory))
            {
                throw new InvalidOperationException($"Simulator definition '{definitionId}' is registered twice.");
            }
        }
    }

    public IReadOnlyList<SimulatorManifest> List() =>
        _factories.Values
            .Select(factory => factory.Manifest)
            .OrderBy(manifest => manifest.DefinitionId, StringComparer.Ordinal)
            .ToList();

    public ISimulatorModelFactory? Find(string? definitionId) =>
        definitionId is not null && _factories.TryGetValue(definitionId, out var factory) ? factory : null;
}

using System.Text.Json;
using ScadaLattice.Application.ProjectTransfer;
using ScadaLattice.Domain.Simulators;

namespace ScadaLattice.Application.Simulators;

/// <summary>
/// The "instances" section of project export, import and copy (SC-02). Carries what an instance was registered
/// with: definition, name and parameters. State and simulation time are runtime data and are never part of it,
/// so an imported instance starts in <see cref="InstanceState.Ready"/> with simulation time zero.
/// </summary>
/// <remarks>
/// On import every instance gets a new id through the shared <see cref="IIdMap"/> with the kind
/// <see cref="InstanceKind"/>. The "tags" section (SC-04) maps the source of a tag with the same kind, so the
/// imported tags point to the imported instances. Tags are written by the "tags" section only; this section
/// never registers them. Register this section before the "tags" section.
/// </remarks>
public sealed class InstancesConfigSection : IProjectConfigSection
{
    public const string SectionName = "instances";
    public const string SectionVersion = "1.0";

    /// <summary>Id map and <see cref="ConfigReference"/> kind of a simulator instance.</summary>
    public const string InstanceKind = "instance";

    private readonly ISimulatorInstanceRepository _instances;
    private readonly ISimulatorCatalog _catalog;

    public InstancesConfigSection(ISimulatorInstanceRepository instances, ISimulatorCatalog catalog)
    {
        _instances = instances ?? throw new ArgumentNullException(nameof(instances));
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
    }

    public string Name => SectionName;

    public string Version => SectionVersion;

    public async Task<JsonElement> ExportAsync(Guid projectId, CancellationToken cancellationToken = default)
    {
        var instances = await _instances.ListAsync(projectId, cancellationToken).ConfigureAwait(false);
        return InstanceSectionFormat.Write(instances);
    }

    /// <summary>Checks the data against the format and the simulator catalog, without touching storage.</summary>
    public SectionManifest Describe(JsonElement data)
    {
        var (instances, issues) = Read(data);
        return new SectionManifest(
            instances.Select(instance => new ConfigReference(InstanceKind, instance.Id.ToString("D"))).ToList().AsReadOnly(),
            Array.Empty<ConfigReference>(),
            Array.Empty<Guid>(),
            issues);
    }

    /// <summary>
    /// Adds the instances to the destination project. Runs in the caller's transaction and does not start its
    /// own; it does not change the project's configuration version and does not write tags.
    /// </summary>
    public async Task ImportAsync(
        Guid destinationProjectId,
        JsonElement data,
        IIdMap idMap,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(idMap);

        var (instances, issues) = Read(data);
        if (issues.Count > 0)
        {
            throw new InvalidOperationException("The instances section must be described without issues before it is imported.");
        }

        foreach (var entry in instances)
        {
            var instance = SimulatorInstance.CreateReady(
                idMap.Map(InstanceKind, entry.Id),
                destinationProjectId,
                entry.DefinitionId,
                entry.Name,
                entry.Parameters);
            await _instances.AddAsync(instance, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// The format checks plus the two checks that need the catalog: the simulator must be available and must
    /// accept the parameters, exactly as at registration.
    /// </summary>
    private (IReadOnlyList<InstanceEntry> Instances, IReadOnlyList<SectionIssue> Issues) Read(JsonElement data)
    {
        var (entries, formatIssues) = InstanceSectionFormat.Read(data);
        var instances = new List<InstanceEntry>();
        var issues = new List<SectionIssue>(formatIssues);

        foreach (var entry in entries)
        {
            var factory = _catalog.Find(entry.DefinitionId);
            if (factory is null)
            {
                issues.Add(new SectionIssue($"{entry.Path}.definitionId", "The simulator definition is not available."));
                continue;
            }

            try
            {
                InstanceParameterRules.Require(factory, entry.Parameters);
                instances.Add(entry);
            }
            catch (InvalidInstanceException exception)
            {
                issues.Add(new SectionIssue($"{entry.Path}.{exception.Field}", exception.Message));
            }
        }

        return (instances.AsReadOnly(), issues.AsReadOnly());
    }
}
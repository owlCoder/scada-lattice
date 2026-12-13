using ScadaLattice.Domain.Simulators;

namespace ScadaLattice.Infrastructure.SimulatorRegistry;

/// <summary>
/// Process-local store of simulator instances for Development and tests. Instances are immutable,
/// so the stored objects can be returned as they are.
/// </summary>
public sealed class InMemorySimulatorInstanceRepository : ISimulatorInstanceRepository
{
    private readonly object _gate = new();
    private readonly Dictionary<Guid, SimulatorInstance> _instances = new();

    public Task AddAsync(SimulatorInstance instance, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(instance);

        lock (_gate)
        {
            if (_instances.ContainsKey(instance.Id))
            {
                throw new InvalidOperationException("An instance with this id is already stored.");
            }

            if (NameTaken(instance.ProjectId, instance.Name))
            {
                throw new DuplicateInstanceNameException(instance.ProjectId);
            }

            _instances[instance.Id] = instance;
        }

        return Task.CompletedTask;
    }

    public Task<SimulatorInstance?> GetAsync(
        Guid projectId,
        Guid instanceId,
        CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            var found = _instances.TryGetValue(instanceId, out var instance) && instance.ProjectId == projectId
                ? instance
                : null;
            return Task.FromResult(found);
        }
    }

    public Task<IReadOnlyList<SimulatorInstance>> ListAsync(
        Guid projectId,
        CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            IReadOnlyList<SimulatorInstance> result = _instances.Values
                .Where(instance => instance.ProjectId == projectId)
                .OrderBy(instance => instance.Name, StringComparer.Ordinal)
                .ToList();
            return Task.FromResult(result);
        }
    }

    public Task<bool> ExistsByNameAsync(Guid projectId, string name, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            return Task.FromResult(NameTaken(projectId, name));
        }
    }

    private bool NameTaken(Guid projectId, string name) =>
        _instances.Values.Any(instance =>
            instance.ProjectId == projectId
            && string.Equals(instance.Name, name, StringComparison.Ordinal));
}

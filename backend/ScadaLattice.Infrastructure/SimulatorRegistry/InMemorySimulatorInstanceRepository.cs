using ScadaLattice.Domain.Simulators;
using ScadaLattice.Infrastructure.ProjectRepository.InMemory;

namespace ScadaLattice.Infrastructure.SimulatorRegistry;

/// <summary>
/// Process-local store of simulator instances for Development and tests. Instances are immutable,
/// so the stored objects can be returned as they are.
/// </summary>
/// /// <summary>The project has no instance with this id. An instance of another project is reported the same way.</summary>

public sealed class InMemorySimulatorInstanceRepository : ISimulatorInstanceRepository, IInMemoryTransactionParticipant
{
    private readonly object _gate = new();
    private Dictionary<Guid, SimulatorInstance> _instances = new();

    public object Capture()
    {
        lock (_gate)
        {
            return new Dictionary<Guid, SimulatorInstance>(_instances);
        }
    }

    public void Restore(object snapshot)
    {
        if (snapshot is not Dictionary<Guid, SimulatorInstance> instances)
        {
            throw new ArgumentException("The snapshot was not captured by an instance repository.", nameof(snapshot));
        }

        lock (_gate)
        {
            _instances = new Dictionary<Guid, SimulatorInstance>(instances);
        }
    }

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

        public Task<bool> RemoveAsync(Guid projectId, Guid instanceId, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            var removed = _instances.TryGetValue(instanceId, out var instance)
                && instance.ProjectId == projectId
                && _instances.Remove(instanceId);
            return Task.FromResult(removed);
        }
    }


    private bool NameTaken(Guid projectId, string name) =>
        _instances.Values.Any(instance =>
            instance.ProjectId == projectId
            && string.Equals(instance.Name, name, StringComparison.Ordinal));
}

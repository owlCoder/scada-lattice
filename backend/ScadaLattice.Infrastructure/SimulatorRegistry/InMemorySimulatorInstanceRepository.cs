using ScadaLattice.Domain.Simulators;
using ScadaLattice.Infrastructure.ProjectRepository.InMemory;

namespace ScadaLattice.Infrastructure.SimulatorRegistry;

/// <summary>
/// Process-local store of simulator instances for Development and tests. Instances are immutable,
/// so the stored objects can be returned as they are. The store takes part in the in-memory unit of work:
/// a failed operation restores the set of instances it had before, while each instance that is still
/// registered keeps the lifecycle state, state version and simulation time it reached in the meantime,
/// because lifecycle operations and simulation steps change them outside that unit of work.
/// </summary>
public sealed class InMemorySimulatorInstanceRepository : ISimulatorInstanceRepository, ISimulatorInstanceStateWriter, IInMemoryTransactionParticipant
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
        if (snapshot is not Dictionary<Guid, SimulatorInstance> captured)
        {
            throw new ArgumentException("The snapshot was not captured by an instance repository.", nameof(snapshot));
        }

        lock (_gate)
        {
            var restored = new Dictionary<Guid, SimulatorInstance>(captured.Count);
            foreach (var (id, before) in captured)
            {
                // Keep the current object when it is the same registration, so a rollback never moves the
                // lifecycle state or the state version of a running instance backwards.
                restored[id] = _instances.TryGetValue(id, out var current)
                    && current.ProjectId == before.ProjectId
                    && HasSameRegistration(before, current)
                        ? current
                        : before;
            }

            _instances = restored;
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

    public Task<bool> TryUpdateAsync(
        SimulatorInstance instance,
        int expectedStateVersion,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(instance);
        cancellationToken.ThrowIfCancellationRequested();

        lock (_gate)
        {
            if (!_instances.TryGetValue(instance.Id, out var stored)
                || stored.ProjectId != instance.ProjectId
                || stored.StateVersion != expectedStateVersion)
            {
                return Task.FromResult(false);
            }

            if (!HasSameRegistration(stored, instance))
            {
                throw new InvalidOperationException(
                    "A state update may change only the lifecycle state, the state version and the simulation time.");
            }

            _instances[instance.Id] = instance;
            return Task.FromResult(true);
        }
    }

    private static bool HasSameRegistration(SimulatorInstance stored, SimulatorInstance next) =>
        string.Equals(stored.DefinitionId, next.DefinitionId, StringComparison.Ordinal)
        && string.Equals(stored.Name, next.Name, StringComparison.Ordinal)
        && stored.Parameters.Count == next.Parameters.Count
        && stored.Parameters.All(pair =>
            next.Parameters.TryGetValue(pair.Key, out var value) && value.Equals(pair.Value));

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
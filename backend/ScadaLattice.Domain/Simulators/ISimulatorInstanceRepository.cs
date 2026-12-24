namespace ScadaLattice.Domain.Simulators;

/// <summary>
/// Port for storing simulator instances. Every query is limited to one project, so an instance of another
/// project behaves as if it did not exist.
/// </summary>
public interface ISimulatorInstanceRepository
{
    /// <summary>
    /// Stores a new instance. Throws <see cref="DuplicateInstanceNameException"/> and writes nothing
    /// when the project already has an instance with the same name.
    /// </summary>
    Task AddAsync(SimulatorInstance instance, CancellationToken cancellationToken = default);

    Task<SimulatorInstance?> GetAsync(Guid projectId, Guid instanceId, CancellationToken cancellationToken = default);

    /// <summary>Instances of the project, ordered by name.</summary>
    Task<IReadOnlyList<SimulatorInstance>> ListAsync(Guid projectId, CancellationToken cancellationToken = default);

    Task<bool> ExistsByNameAsync(Guid projectId, string name, CancellationToken cancellationToken = default);
    /// <summary>Removes the instance and returns true, or returns false when the project has no such instance.</summary>
    Task<bool> RemoveAsync(Guid projectId, Guid instanceId, CancellationToken cancellationToken = default);
}

using ScadaLattice.Domain.Simulators;

namespace ScadaLattice.Application.Simulators.Lifecycle;

/// <summary>
/// Narrow port through which the lifecycle handler reads a simulator instance and stores its next
/// snapshot. It describes only what the lifecycle use case needs; the storage owner (SC-03 member 4,
/// together with SC-02) implements it over the shared instance repository.
/// </summary>
public interface ILifecycleInstanceStore
{
    /// <summary>
    /// Returns the instance when it exists in the given project; an instance of another project is
    /// reported as null so that it is not disclosed.
    /// </summary>
    Task<SimulatorInstance?> GetAsync(
        Guid projectId,
        Guid instanceId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Stores <paramref name="instance"/> only when the stored instance belongs to the same project and its
    /// state version still equals <paramref name="expectedStateVersion"/>, as one atomic step (optimistic
    /// concurrency). Returns false and writes nothing when the instance is missing, belongs to another
    /// project, or was changed in the meantime.
    /// </summary>
    Task<bool> TryUpdateAsync(
        SimulatorInstance instance,
        int expectedStateVersion,
        CancellationToken cancellationToken = default);
}

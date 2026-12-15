namespace ScadaLattice.Domain.Simulators;

/// <summary>
/// Port for storing the next snapshot of an already registered simulator instance (SC-03): a lifecycle change,
/// a simulation step or an applied command. It is kept apart from <see cref="ISimulatorInstanceRepository"/>,
/// so adding it does not break the existing implementations and test doubles of that repository.
/// </summary>
public interface ISimulatorInstanceStateWriter
{
    /// <summary>
    /// Replaces the stored instance with <paramref name="instance"/> as one atomic step, but only when an instance
    /// with the same id is stored in the same project and its state version still equals
    /// <paramref name="expectedStateVersion"/> (optimistic concurrency). Otherwise returns false and writes nothing,
    /// so of two writers that read the same version exactly one succeeds.
    /// </summary>
    /// <remarks>
    /// The new state version is not checked: a simulation step keeps it, and restoring the previous snapshot after a
    /// failed runtime change writes a lower one. Only lifecycle data may change; the definition, the name and the
    /// parameters must stay as registered.
    /// </remarks>
    /// <exception cref="InvalidOperationException">The snapshot changes the definition, the name or the parameters.</exception>
    Task<bool> TryUpdateAsync(
        SimulatorInstance instance,
        int expectedStateVersion,
        CancellationToken cancellationToken = default);
}
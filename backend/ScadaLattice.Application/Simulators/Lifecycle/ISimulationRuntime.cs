using ScadaLattice.Domain.Simulators;

namespace ScadaLattice.Application.Simulators.Lifecycle;

/// <summary>
/// Port to the simulation runtime that owns the live simulator models. It states what the lifecycle
/// handler needs from the runtime; SC-03 member 3 implements it (signatures to be confirmed with them).
/// The handler uses it to serialize work on one instance and to apply a confirmed lifecycle change to
/// the running model.
/// </summary>
/// <remarks>
/// The same per-instance gate must protect simulation ticks, SC-06 commands and lifecycle operations,
/// so that only one of them changes an instance at a time.
/// </remarks>
public interface ISimulationRuntime
{
    /// <summary>
    /// Runs <paramref name="work"/> while holding the exclusive gate of one instance. Work on other
    /// instances is not blocked.
    /// </summary>
    Task<T> RunExclusiveAsync<T>(
        Guid projectId,
        Guid instanceId,
        Func<CancellationToken, Task<T>> work,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Applies a lifecycle change to the live model: start or resume ticking, pause, stop, or
    /// re-initialize the model from its initial parameters on reset. Called while the instance gate
    /// is held. Throws <c>DependencyUnavailableException</c> when the runtime cannot apply the change;
    /// in that case the model must be left as it was.
    /// </summary>
    Task ApplyAsync(
        SimulatorInstance updated,
        LifecycleOperation operation,
        CancellationToken cancellationToken = default);

    void ApplyUnderLock(
        SimulatorInstance updated,
        LifecycleOperation operation);
}

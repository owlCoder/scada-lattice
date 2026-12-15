using ScadaLattice.Application.Simulators.Lifecycle;
using ScadaLattice.Domain.Simulators;

namespace ScadaLattice.Infrastructure.SimulatorRegistry;

/// <summary>
/// Lifecycle view of the shared simulator instance store. It reads through the instance repository that
/// registration writes to and stores changes through the conditional state update, so lifecycle operations,
/// simulation steps and simulator commands all read and change the same stored instance.
/// </summary>
/// <remarks>
/// It keeps no state of its own and is safe to share as a singleton, which the simulation worker needs.
/// Both dependencies must be the same store object; otherwise a registered instance would not be found here.
/// </remarks>
public sealed class LifecycleInstanceStore : ILifecycleInstanceStore
{
    private readonly ISimulatorInstanceRepository _instances;
    private readonly ISimulatorInstanceStateWriter _states;

    public LifecycleInstanceStore(ISimulatorInstanceRepository instances, ISimulatorInstanceStateWriter states)
    {
        _instances = instances ?? throw new ArgumentNullException(nameof(instances));
        _states = states ?? throw new ArgumentNullException(nameof(states));
    }

    /// <inheritdoc />
    public Task<SimulatorInstance?> GetAsync(
        Guid projectId,
        Guid instanceId,
        CancellationToken cancellationToken = default) =>
        _instances.GetAsync(projectId, instanceId, cancellationToken);

    /// <inheritdoc />
    public Task<bool> TryUpdateAsync(
        SimulatorInstance instance,
        int expectedStateVersion,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(instance);
        return _states.TryUpdateAsync(instance, expectedStateVersion, cancellationToken);
    }
}
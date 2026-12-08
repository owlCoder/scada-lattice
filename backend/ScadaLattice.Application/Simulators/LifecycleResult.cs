using ScadaLattice.Domain.Simulators;

namespace ScadaLattice.Application.Simulators;

/// <summary>
/// Confirmed result of a simulator instance lifecycle operation.
/// </summary>
public sealed record LifecycleResult(
    Guid InstanceId,
    InstanceState State,
    int StateVersion,
    TimeSpan SimulatedAt);

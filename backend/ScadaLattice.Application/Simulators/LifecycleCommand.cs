namespace ScadaLattice.Application.Simulators;

/// <summary>
/// Identifies the simulator instance and the expected state version
/// for a lifecycle operation.
/// </summary>
public sealed record LifecycleCommand(
    Guid ProjectId,
    Guid InstanceId,
    int ExpectedStateVersion);

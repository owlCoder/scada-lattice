
using ScadaLattice.Simulators.Sdk;

namespace ScadaLattice.Application.Simulators.Lifecycle;

/// <summary>
/// Result of one successful simulation step.
/// </summary>
public sealed record SimulationStepOutput(
    Guid ProjectId,
    Guid InstanceId,
    long Sequence,
    TimeSpan SimulatedAt,
    IReadOnlyList<TagSample> Samples);

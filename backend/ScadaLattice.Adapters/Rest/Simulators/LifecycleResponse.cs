
namespace ScadaLattice.Adapters.Rest.Simulators;

/// <summary>
/// Successful response body for simulator instance lifecycle operations.
/// </summary>
public sealed record LifecycleResponse(
    Guid InstanceId,
    string State,
    int StateVersion,
    double SimulatedAtSeconds);


namespace ScadaLattice.Application.Simulators.Lifecycle;

/// <summary>
/// Publishes simulation step output to the telemetry pipeline.
/// </summary>
public interface ITelemetryPublisher
{
    Task PublishAsync(
        SimulationStepOutput output,
        CancellationToken cancellationToken = default);
}

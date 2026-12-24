using System.Collections.Concurrent;
using ScadaLattice.Application.Simulators.Lifecycle;

namespace ScadaLattice.Infrastructure.SimulationTelemetry;

/// <summary>
/// Telemetry publisher for development and tests while no telemetry intake is connected. It keeps the latest step of
/// each instance and counts the accepted steps, so a running simulation can be observed without a historian.
/// </summary>
/// <remarks>
/// Thread-safe and meant to be shared as a singleton. Register it with TryAdd so that a real intake adapter registered
/// earlier is kept. Nothing is stored durably: the steps are lost when the process stops.
/// </remarks>
public sealed class InMemoryTelemetryPublisher : ITelemetryPublisher
{
    private readonly ConcurrentDictionary<(Guid ProjectId, Guid InstanceId), SimulationStepOutput> _latest = new();
    private long _publishedCount;

    /// <summary>Number of steps accepted by this publisher, for all instances.</summary>
    public long PublishedCount => Interlocked.Read(ref _publishedCount);

    /// <summary>
    /// Accepts one step. A step with a lower sequence than the one already kept for its instance is counted but does
    /// not replace it, so the kept step is always the newest.
    /// </summary>
    /// <exception cref="ArgumentException">The step breaks the simulation step contract.</exception>
    public Task PublishAsync(SimulationStepOutput output, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(output);
        cancellationToken.ThrowIfCancellationRequested();
        EnsureValid(output);

        _latest.AddOrUpdate(
            (output.ProjectId, output.InstanceId),
            output,
            (_, kept) => output.Sequence > kept.Sequence ? output : kept);
        Interlocked.Increment(ref _publishedCount);
        return Task.CompletedTask;
    }

    /// <summary>The newest step of the instance, or null when the instance has published nothing.</summary>
    public SimulationStepOutput? GetLatest(Guid projectId, Guid instanceId) =>
        _latest.TryGetValue((projectId, instanceId), out var output) ? output : null;

    private static void EnsureValid(SimulationStepOutput output)
    {
        if (output.ProjectId == Guid.Empty)
        {
            throw new ArgumentException("The project id must not be empty.", nameof(output));
        }

        if (output.InstanceId == Guid.Empty)
        {
            throw new ArgumentException("The instance id must not be empty.", nameof(output));
        }

        if (output.Sequence < 1)
        {
            throw new ArgumentException("The sequence must start at 1.", nameof(output));
        }

        if (output.SimulatedAt <= TimeSpan.Zero)
        {
            throw new ArgumentException("The simulation time after a step must be positive.", nameof(output));
        }

        if (output.Samples is null)
        {
            throw new ArgumentException("The samples must not be null.", nameof(output));
        }
    }
}

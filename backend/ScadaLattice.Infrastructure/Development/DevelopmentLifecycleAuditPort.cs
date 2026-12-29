using System.Collections.Concurrent;
using ScadaLattice.Application.Simulators.Lifecycle;

namespace ScadaLattice.Infrastructure.Development;

/// <summary>
/// In-memory lifecycle audit stub for tests and local development while the SC-09 adapter is
/// unavailable. Must not be registered outside the Development environment in the application;
/// register it with TryAdd so that a real SC-09 adapter registered earlier is kept.
/// Events are lost when this instance is discarded or the process stops.
/// </summary>
public sealed class DevelopmentLifecycleAuditPort : ILifecycleAuditPort
{
    private readonly ConcurrentQueue<LifecycleAuditEvent> _events = new();

    /// <summary>Snapshot of events accepted by this instance.</summary>
    public IReadOnlyList<LifecycleAuditEvent> Events => _events.ToArray();

    public Task WriteAsync(LifecycleAuditEvent auditEvent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(auditEvent);
        cancellationToken.ThrowIfCancellationRequested();
        _events.Enqueue(auditEvent);
        return Task.CompletedTask;
    }
}

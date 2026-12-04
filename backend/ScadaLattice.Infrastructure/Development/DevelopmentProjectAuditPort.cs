using System.Collections.Concurrent;
using ScadaLattice.Application.Projects;

namespace ScadaLattice.Infrastructure.Development;

/// <summary>
/// In-memory audit stub for tests and local development while SC-09 is unavailable.
/// Must not be registered outside the Development environment in the application.
/// Events are lost when this instance is discarded or the process stops.
/// </summary>
public sealed class DevelopmentProjectAuditPort : IProjectAuditPort
{
    private readonly ConcurrentQueue<ProjectAuditEvent> _events = new();

    /// <summary>Snapshot of events accepted by this instance.</summary>
    public IReadOnlyList<ProjectAuditEvent> Events => _events.ToArray();

    public Task WriteAsync(ProjectAuditEvent auditEvent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(auditEvent);
        cancellationToken.ThrowIfCancellationRequested();
        _events.Enqueue(auditEvent);
        return Task.CompletedTask;
    }
}

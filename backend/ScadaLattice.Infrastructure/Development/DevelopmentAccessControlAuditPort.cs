using System.Collections.Concurrent;
using ScadaLattice.Application.AccessControl;

namespace ScadaLattice.Infrastructure.Development;

/// <summary>
/// In-memory SC-12 audit stub for tests and local development until the SC-09 adapter is available.
/// Register it with TryAddSingleton so it never replaces the real adapter.
/// Events are lost when this instance is discarded or the process stops.
/// </summary>
public sealed class DevelopmentAccessControlAuditPort : IAccessControlAuditPort
{
    private readonly ConcurrentQueue<AccessControlAuditEvent> _events = new();

    /// <summary>Snapshot of events accepted by this instance.</summary>
    public IReadOnlyList<AccessControlAuditEvent> Events => _events.ToArray();

    public Task WriteAsync(AccessControlAuditEvent auditEvent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(auditEvent);
        cancellationToken.ThrowIfCancellationRequested();
        _events.Enqueue(auditEvent);
        return Task.CompletedTask;
    }
}

using System.Collections.Concurrent;
using ScadaLattice.Application.Simulators;

namespace ScadaLattice.Infrastructure.SimulatorRegistry;

/// <summary>
/// Keeps the simulator audit events in memory until the SC-09 adapter for <see cref="ISimulatorAuditPort"/>
/// is registered. It is registered with TryAdd, so the real adapter always wins.
/// </summary>
public sealed class DevelopmentSimulatorAudit : ISimulatorAuditPort
{
    private readonly ConcurrentQueue<SimulatorAuditEvent> _events = new();

    public IReadOnlyList<SimulatorAuditEvent> ReadEvents() => _events.ToArray();

    public Task WriteAsync(SimulatorAuditEvent auditEvent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(auditEvent);
        cancellationToken.ThrowIfCancellationRequested();
        _events.Enqueue(auditEvent);
        return Task.CompletedTask;
    }
}
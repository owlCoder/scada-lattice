using System.Collections.Concurrent;
using ScadaLattice.Application.Commands;

namespace ScadaLattice.Infrastructure.Commands.Development;

public sealed class DevelopmentCommandAudit : ICommandAuditPort
{
    private readonly ConcurrentQueue<CommandAuditEvent> _events = new();

    public IReadOnlyList<CommandAuditEvent> ReadEvents() => _events.ToArray();

    public Task WriteAsync(CommandAuditEvent auditEvent, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _events.Enqueue(auditEvent);
        return Task.CompletedTask;
    }
}

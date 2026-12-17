using ScadaLattice.Domain.Audit;

namespace ScadaLattice.AuditTests.Writing;

internal sealed class RecordingAuditRepository : IAuditEventRepository
{
    public List<AuditEvent> Events { get; } = new();
    public Exception? FailWith { get; set; }

    public Task AppendAsync(AuditEvent auditEvent, CancellationToken cancellationToken = default)
    {
        if (FailWith is not null)
        {
            throw FailWith;
        }

        Events.Add(auditEvent);
        return Task.CompletedTask;
    }

    public Task<AuditEventPage> QueryAsync(AuditEventQuery query, CancellationToken cancellationToken = default)
        => throw new NotSupportedException();
}
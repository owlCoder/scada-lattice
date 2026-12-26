namespace ScadaLattice.Infrastructure.AuditRepository.InMemory;

using ScadaLattice.Domain.Audit;

/// <summary>
/// Process-local audit store for tests and local development. Events are lost when the process stops.
/// <see cref="AuditEvent"/> is immutable, so stored events can be handed out without copying.
/// </summary>
public sealed class InMemoryAuditEventRepository : IAuditEventRepository
{
    private readonly object _gate = new();
    private readonly List<AuditEvent> _events = new();

    public Task AppendAsync(AuditEvent auditEvent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(auditEvent);
        cancellationToken.ThrowIfCancellationRequested();

        lock (_gate)
        {
            if (_events.Any(stored => stored.Id == auditEvent.Id))
            {
                throw new DuplicateAuditEventException(auditEvent.Id);
            }

            _events.Add(auditEvent);
        }

        return Task.CompletedTask;
    }

    public Task<AuditEventPage> QueryAsync(AuditEventQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        query.Validate();
        cancellationToken.ThrowIfCancellationRequested();

        AuditEvent[] snapshot;
        lock (_gate)
        {
            snapshot = _events.ToArray();
        }

        var matching = snapshot.Where(auditEvent => Matches(auditEvent, query));

        // The id text is lowercase hex, so ordinal comparison orders ids the same way PostgreSQL orders uuid values.
        var ordered = query.NewestFirst
            ? matching.OrderByDescending(auditEvent => auditEvent.OccurredAt)
                .ThenByDescending(auditEvent => auditEvent.Id.ToString(), StringComparer.Ordinal)
            : matching.OrderBy(auditEvent => auditEvent.OccurredAt)
                .ThenBy(auditEvent => auditEvent.Id.ToString(), StringComparer.Ordinal);

        var all = ordered.ToList();
        var items = all
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .ToList();

        return Task.FromResult(new AuditEventPage(items, all.Count, query.Page, query.PageSize));
    }

    private static bool Matches(AuditEvent auditEvent, AuditEventQuery query) =>
        (query.ProjectId is null || auditEvent.ProjectId == query.ProjectId)
        && (query.Category is null || auditEvent.Category == query.Category)
        && (query.ActorId is null || string.Equals(auditEvent.ActorId, query.ActorId, StringComparison.Ordinal))
        && (query.InstanceId is null || auditEvent.InstanceId == query.InstanceId)
        && (query.From is null || auditEvent.OccurredAt >= query.From)
        && (query.To is null || auditEvent.OccurredAt < query.To)
        && (query.CorrelationId is null
            || string.Equals(auditEvent.CorrelationId, query.CorrelationId, StringComparison.Ordinal));
}

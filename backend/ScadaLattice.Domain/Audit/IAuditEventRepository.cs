namespace ScadaLattice.Domain.Audit;

/// <summary>
/// Port for storing audit events. It can only add and search. There is deliberately no way to change or delete
/// an event, so nobody who holds this port can alter the audit (SC-09).
/// </summary>
public interface IAuditEventRepository
{
    /// <summary>Stores a new event. Fails with <see cref="DuplicateAuditEventException"/> when the id is already stored.</summary>
    Task AppendAsync(AuditEvent auditEvent, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds events matching the query, ordered by time and then by id so that equal times keep a stable order.
    /// Fails with <see cref="InvalidAuditQueryException"/> when the query cannot be used.
    /// </summary>
    Task<AuditEventPage> QueryAsync(AuditEventQuery query, CancellationToken cancellationToken = default);
}

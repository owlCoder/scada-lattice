namespace ScadaLattice.Domain.Audit;

/// <summary>An event with this id is already stored. Audit events are never replaced.</summary>
public sealed class DuplicateAuditEventException : AuditException
{
    public const string ErrorCode = "AUDIT_EVENT_DUPLICATE";

    public DuplicateAuditEventException(Guid eventId)
        : base(ErrorCode, $"Audit event {eventId} is already stored.")
    {
        EventId = eventId;
    }

    public Guid EventId { get; }
}

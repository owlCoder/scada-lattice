using ScadaLattice.Domain.Audit;

namespace ScadaLattice.Infrastructure.AuditRepository.Postgres;

internal static class AuditMapper
{
    public static AuditRecord ToRecord(AuditEvent auditEvent) => new()
    {
        Id = auditEvent.Id,
        OccurredAt = auditEvent.OccurredAt,
        Category = ToText(auditEvent.Category),
        Action = auditEvent.Action,
        Outcome = ToText(auditEvent.Outcome),
        CorrelationId = auditEvent.CorrelationId,
        ActorId = auditEvent.ActorId,
        ProjectId = auditEvent.ProjectId,
        InstanceId = auditEvent.InstanceId,
        ResourceId = auditEvent.ResourceId,
        Reason = auditEvent.Reason,
        PreviousState = auditEvent.PreviousState,
        NewState = auditEvent.NewState,
        Version = auditEvent.Version
    };

    /// <summary>Rebuilds the event through <see cref="AuditEvent.Create"/>, so stored rows obey the same rules.</summary>
    public static AuditEvent ToDomain(AuditRecord row) => AuditEvent.Create(
        row.Id,
        row.OccurredAt.ToUniversalTime(),
        Enum.Parse<AuditCategory>(row.Category, ignoreCase: true),
        row.Action,
        Enum.Parse<AuditOutcome>(row.Outcome, ignoreCase: true),
        row.CorrelationId,
        row.ActorId,
        row.ProjectId,
        row.InstanceId,
        row.ResourceId,
        row.Reason,
        row.PreviousState,
        row.NewState,
        row.Version);

    public static string ToText(AuditCategory category) => category.ToString().ToUpperInvariant();

    public static string ToText(AuditOutcome outcome) => outcome.ToString().ToUpperInvariant();
}

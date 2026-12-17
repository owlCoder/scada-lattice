using ScadaLattice.Domain.Audit;

namespace ScadaLattice.Application.HMI;

public sealed record HmiAuditEvent(
    Guid EventId,
    DateTimeOffset OccurredAt,
    string ActorId,
    string Action,
    Guid ProjectId,
    Guid? ResourceId,
    AuditOutcome Outcome,
    string? Reason,
    string CorrelationId,
    IReadOnlyDictionary<string, string>? Details = null);

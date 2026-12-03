namespace ScadaLattice.Application.Projects;

/// <summary>
/// Project-operation audit data sent to SC-09, independent of its storage implementation.
/// </summary>
/// <param name="EventId">Unique identifier of this event.</param>
/// <param name="OccurredAt">Real event time in UTC, with offset +00:00.</param>
/// <param name="ActorId">Authenticated user identifier, or null for an unauthenticated attempt.</param>
/// <param name="Action">Operation name, such as project.create or project.copy.</param>
/// <param name="ResourceId">Affected project identifier, or null when no project has been created or targeted.</param>
/// <param name="Outcome">Operation outcome, such as SUCCEEDED, DENIED, or FAILED.</param>
/// <param name="Reason">Stable reason code when applicable; must not contain secrets or internal exception details.</param>
/// <param name="CorrelationId">Identifier linking the request, response, and audit event.</param>
public sealed record ProjectAuditEvent(
    Guid EventId,
    DateTimeOffset OccurredAt,
    string? ActorId,
    string Action,
    Guid? ResourceId,
    string Outcome,
    string? Reason,
    string CorrelationId);

namespace ScadaLattice.Application.Simulators.Lifecycle;

/// <summary>
/// One audited lifecycle request. It never carries credentials or tokens.
/// </summary>
/// <param name="EventId">Unique identifier of the audit event.</param>
/// <param name="OccurredAt">UTC time at which the outcome was decided.</param>
/// <param name="ActorId">Authenticated user, or null when the caller is unauthenticated.</param>
/// <param name="ProjectId">Project addressed by the request.</param>
/// <param name="InstanceId">Simulator instance addressed by the request.</param>
/// <param name="Action">Audit action, one of <see cref="LifecycleAuditActions"/>.</param>
/// <param name="Outcome">One of <see cref="LifecycleAuditOutcomes"/>.</param>
/// <param name="Reason">Stable error code; null only when the outcome is succeeded.</param>
/// <param name="CorrelationId">Request correlation identifier.</param>
/// <param name="PreviousState">Lifecycle state before the operation, when known (e.g. READY).</param>
/// <param name="NewState">Lifecycle state after a successful operation (e.g. RUNNING).</param>
/// <param name="PreviousStateVersion">State version before the operation, when known.</param>
/// <param name="NewStateVersion">State version after a successful operation.</param>
public sealed record LifecycleAuditEvent(
    Guid EventId,
    DateTimeOffset OccurredAt,
    string? ActorId,
    Guid ProjectId,
    Guid InstanceId,
    string Action,
    string Outcome,
    string? Reason,
    string CorrelationId,
    string? PreviousState = null,
    string? NewState = null,
    int? PreviousStateVersion = null,
    int? NewStateVersion = null);

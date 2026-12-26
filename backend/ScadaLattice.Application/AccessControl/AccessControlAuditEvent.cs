namespace ScadaLattice.Application.AccessControl;

/// <summary>
/// SC-12 access-control audit data sent to SC-09, independent of its storage implementation.
/// All actions are in the Security category.
/// </summary>
/// <param name="EventId">New identifier for every event.</param>
/// <param name="OccurredAt">Real event time in UTC, with offset +00:00, from <see cref="TimeProvider"/>.</param>
/// <param name="ActorId">Authenticated user identifier, or null when nobody is signed in. Never empty text.</param>
/// <param name="Action">One of <see cref="AccessControlAuditActions"/>.</param>
/// <param name="ProjectId">Project whose permissions change; null for <c>auth.login</c>. Never <see cref="Guid.Empty"/>.</param>
/// <param name="ResourceId">
/// User whose role changes or who is removed, as text of at most 128 characters; null for <c>auth.login</c>,
/// because the typed user name may contain a password.
/// </param>
/// <param name="Outcome">One of <see cref="AccessControlAuditOutcomes"/>.</param>
/// <param name="Reason">Upper-case code; required unless the outcome is SUCCEEDED, and forbidden when it is.</param>
/// <param name="CorrelationId">Identifier linking the request, response and audit event, from the correlation context.</param>
/// <param name="PreviousState">Valid JSON such as <c>{"role":"viewer"}</c>, or null. Never passwords or tokens.</param>
/// <param name="NewState">Valid JSON such as <c>{"role":"operator"}</c>, or null. Never passwords or tokens.</param>
public sealed record AccessControlAuditEvent(
    Guid EventId,
    DateTimeOffset OccurredAt,
    string? ActorId,
    string Action,
    Guid? ProjectId,
    string? ResourceId,
    string Outcome,
    string? Reason,
    string CorrelationId,
    string? PreviousState = null,
    string? NewState = null);

using ScadaLattice.Domain.Audit;

namespace ScadaLattice.Adapters.Rest.Events;

/// <summary>
/// Successful response body for GET /api/v1/events. TotalCount counts all matching events, not only this page.
/// </summary>
public sealed record SearchEventsResponse(
    IReadOnlyList<EventResponse> Items,
    int TotalCount,
    int Page,
    int PageSize)
{
    public static SearchEventsResponse From(AuditEventPage page) => new(
        page.Items.Select(EventResponse.From).ToArray(), page.TotalCount, page.Page, page.PageSize);
}

/// <summary>
/// One audit event (specification section 9.4). PreviousState and NewState are JSON text, not nested objects.
/// </summary>
public sealed record EventResponse(
    Guid EventId,
    DateTimeOffset OccurredAt,
    string Category,
    string Action,
    string Outcome,
    string? Reason,
    string CorrelationId,
    string? ActorId,
    Guid? ProjectId,
    Guid? InstanceId,
    string? ResourceId,
    string? PreviousState,
    string? NewState,
    string? Version)
{
    public static EventResponse From(AuditEvent auditEvent) => new(
        auditEvent.Id,
        auditEvent.OccurredAt,
        auditEvent.Category switch
        {
            AuditCategory.Security => "SECURITY",
            AuditCategory.Configuration => "CONFIGURATION",
            AuditCategory.Process => "PROCESS",
            _ => throw new InvalidOperationException("Unknown audit category.")
        },
        auditEvent.Action,
        auditEvent.Outcome switch
        {
            AuditOutcome.Succeeded => "SUCCEEDED",
            AuditOutcome.Denied => "DENIED",
            AuditOutcome.Failed => "FAILED",
            _ => throw new InvalidOperationException("Unknown audit outcome.")
        },
        auditEvent.Reason,
        auditEvent.CorrelationId,
        auditEvent.ActorId,
        auditEvent.ProjectId,
        auditEvent.InstanceId,
        auditEvent.ResourceId,
        auditEvent.PreviousState,
        auditEvent.NewState,
        auditEvent.Version);
}

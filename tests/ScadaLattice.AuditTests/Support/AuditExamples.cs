using ScadaLattice.Domain.Audit;

namespace ScadaLattice.AuditTests.Support;

internal static class AuditExamples
{
    public static readonly DateTimeOffset OccurredAt = new(2026, 10, 8, 12, 0, 0, TimeSpan.Zero);

    public static Guid IdEndingIn(int number) => Guid.Parse($"00000000-0000-0000-0000-{number:D12}");

    /// <summary>A valid succeeded event. Pass only the values a test cares about.</summary>
    public static AuditEvent Create(
        Guid? id = null,
        DateTimeOffset? occurredAt = null,
        AuditCategory category = AuditCategory.Process,
        string action = "command.execute",
        AuditOutcome outcome = AuditOutcome.Succeeded,
        string correlationId = "req-0001",
        string? actorId = "operator-1",
        Guid? projectId = null,
        Guid? instanceId = null,
        string? resourceId = null,
        string? reason = null,
        string? previousState = null,
        string? newState = null,
        string? version = null) =>
        AuditEvent.Create(
            id ?? Guid.NewGuid(),
            occurredAt ?? OccurredAt,
            category,
            action,
            outcome,
            correlationId,
            actorId,
            projectId,
            instanceId,
            resourceId,
            reason,
            previousState,
            newState,
            version);
}

using System.Text.Json;
using System.Text.RegularExpressions;
using ScadaLattice.Application.Abstractions;
using ScadaLattice.Application.AccessControl;
using ScadaLattice.Domain.Audit;

namespace ScadaLattice.ProjectTests.Support;

/// <summary>Correlation context with a fixed identifier, for handler tests without HTTP.</summary>
internal sealed record FixedCorrelation(string CorrelationId) : ICorrelationContext;

/// <summary>
/// The SC-09 field rules. Every event is also passed through the real SC-09 validator, <see cref="AuditEvent.Create"/>,
/// so a test fails when the SC-09 store would refuse an SC-12 event.
/// </summary>
internal static partial class AccessControlAuditRules
{
    private static readonly string[] Outcomes =
        [AccessControlAuditOutcomes.Succeeded, AccessControlAuditOutcomes.Denied, AccessControlAuditOutcomes.Failed];

    [GeneratedRegex("^[a-z]+(\\.[a-z_]+)+$")]
    private static partial Regex ActionFormat();

    [GeneratedRegex("^[A-Z][A-Z0-9_]*$")]
    private static partial Regex ReasonFormat();

    public static void AssertValid(AccessControlAuditEvent auditEvent)
    {
        Assert.NotEqual(Guid.Empty, auditEvent.EventId);
        Assert.Equal(TimeSpan.Zero, auditEvent.OccurredAt.Offset);
        Assert.NotEqual("", auditEvent.ActorId?.Trim());
        Assert.Matches(ActionFormat(), auditEvent.Action);
        Assert.NotEqual(Guid.Empty, auditEvent.ProjectId);
        Assert.True(auditEvent.ResourceId is null or { Length: > 0 and <= 128 }, "ResourceId must be 1-128 characters or null.");
        Assert.Contains(auditEvent.Outcome, Outcomes);
        if (auditEvent.Outcome == AccessControlAuditOutcomes.Succeeded)
        {
            Assert.Null(auditEvent.Reason);
        }
        else
        {
            Assert.NotNull(auditEvent.Reason);
            Assert.Matches(ReasonFormat(), auditEvent.Reason);
        }

        Assert.False(string.IsNullOrWhiteSpace(auditEvent.CorrelationId));
        AssertJsonOrNull(auditEvent.PreviousState);
        AssertJsonOrNull(auditEvent.NewState);
        AssertAcceptedBySc09(auditEvent);
    }

    /// <summary>Throws InvalidAuditEventException when the SC-09 store would refuse the event.</summary>
    private static void AssertAcceptedBySc09(AccessControlAuditEvent auditEvent) =>
        AuditEvent.Create(
            id: auditEvent.EventId,
            occurredAt: auditEvent.OccurredAt,
            category: AuditCategory.Security,
            action: auditEvent.Action,
            outcome: auditEvent.Outcome switch
            {
                AccessControlAuditOutcomes.Succeeded => AuditOutcome.Succeeded,
                AccessControlAuditOutcomes.Denied => AuditOutcome.Denied,
                _ => AuditOutcome.Failed,
            },
            correlationId: auditEvent.CorrelationId,
            actorId: auditEvent.ActorId,
            projectId: auditEvent.ProjectId,
            resourceId: auditEvent.ResourceId,
            reason: auditEvent.Reason,
            previousState: auditEvent.PreviousState,
            newState: auditEvent.NewState);

    public static void AssertAllValid(IEnumerable<AccessControlAuditEvent> events)
    {
        var list = events.ToList();
        Assert.All(list, AssertValid);
        Assert.Equal(list.Count, list.Select(auditEvent => auditEvent.EventId).Distinct().Count());
    }

    /// <summary>Fails if any text field of any event contains one of the given secrets.</summary>
    public static void AssertContainsNone(IEnumerable<AccessControlAuditEvent> events, params string[] secrets)
    {
        foreach (var auditEvent in events)
        {
            var text = JsonSerializer.Serialize(auditEvent);
            foreach (var secret in secrets)
            {
                Assert.DoesNotContain(secret, text, StringComparison.Ordinal);
            }
        }
    }

    private static void AssertJsonOrNull(string? json)
    {
        if (json is not null)
        {
            using var _ = JsonDocument.Parse(json);
        }
    }
}

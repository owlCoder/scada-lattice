using ScadaLattice.AuditTests.Support;
using ScadaLattice.Domain.Audit;

namespace ScadaLattice.AuditTests.Domain;

public sealed class AuditEventTests
{
    [Fact]
    public void Create_keeps_every_value_and_trims_text()
    {
        var id = Guid.NewGuid();
        var projectId = Guid.NewGuid();
        var instanceId = Guid.NewGuid();

        var auditEvent = AuditEvent.Create(
            id,
            AuditExamples.OccurredAt,
            AuditCategory.Configuration,
            "alarm_rule.update",
            AuditOutcome.Succeeded,
            " req-0019 ",
            actorId: " engineer-1 ",
            projectId: projectId,
            instanceId: instanceId,
            resourceId: " high-level ",
            previousState: "{\"threshold\":85}",
            newState: "{\"threshold\":90}",
            version: " 8 ");

        Assert.Equal(id, auditEvent.Id);
        Assert.Equal(AuditExamples.OccurredAt, auditEvent.OccurredAt);
        Assert.Equal(AuditCategory.Configuration, auditEvent.Category);
        Assert.Equal("alarm_rule.update", auditEvent.Action);
        Assert.Equal(AuditOutcome.Succeeded, auditEvent.Outcome);
        Assert.Equal("req-0019", auditEvent.CorrelationId);
        Assert.Equal("engineer-1", auditEvent.ActorId);
        Assert.Equal(projectId, auditEvent.ProjectId);
        Assert.Equal(instanceId, auditEvent.InstanceId);
        Assert.Equal("high-level", auditEvent.ResourceId);
        Assert.Null(auditEvent.Reason);
        Assert.Equal("{\"threshold\":85}", auditEvent.PreviousState);
        Assert.Equal("{\"threshold\":90}", auditEvent.NewState);
        Assert.Equal("8", auditEvent.Version);
    }

    [Fact]
    public void Create_with_only_required_values_leaves_the_rest_empty()
    {
        var auditEvent = AuditEvent.Create(
            Guid.NewGuid(),
            AuditExamples.OccurredAt,
            AuditCategory.Security,
            "auth.login",
            AuditOutcome.Denied,
            "req-0002",
            reason: "UNAUTHENTICATED");

        Assert.Null(auditEvent.ActorId);
        Assert.Null(auditEvent.ProjectId);
        Assert.Null(auditEvent.InstanceId);
        Assert.Null(auditEvent.ResourceId);
        Assert.Null(auditEvent.PreviousState);
        Assert.Null(auditEvent.NewState);
        Assert.Null(auditEvent.Version);
        Assert.Equal("UNAUTHENTICATED", auditEvent.Reason);
    }

    [Fact]
    public void Create_rejects_an_empty_id()
    {
        var exception = Assert.Throws<InvalidAuditEventException>(() => AuditExamples.Create(id: Guid.Empty));

        Assert.Equal(InvalidAuditEventException.ErrorCode, exception.Code);
    }

    [Fact]
    public void Create_rejects_a_time_that_is_not_utc()
    {
        var local = new DateTimeOffset(2026, 10, 8, 14, 0, 0, TimeSpan.FromHours(2));

        Assert.Throws<InvalidAuditEventException>(() => AuditExamples.Create(occurredAt: local));
    }

    [Fact]
    public void Create_rejects_an_unknown_category_or_outcome()
    {
        Assert.Throws<InvalidAuditEventException>(() => AuditExamples.Create(category: (AuditCategory)99));
        Assert.Throws<InvalidAuditEventException>(() => AuditExamples.Create(outcome: (AuditOutcome)99, reason: "FORBIDDEN"));
    }

    [Theory]
    [InlineData("command.execute")]
    [InlineData("alarm_rule.update")]
    [InlineData("user.role.assign")]
    [InlineData("tag.quality_change")]
    public void Create_accepts_area_dot_verb_actions(string action)
    {
        Assert.Equal(action, AuditExamples.Create(action: action).Action);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("command")]
    [InlineData("Command.execute")]
    [InlineData("command.Execute")]
    [InlineData("command..execute")]
    [InlineData(".execute")]
    [InlineData("command.")]
    [InlineData("command execute")]
    [InlineData("1command.execute")]
    public void Create_rejects_actions_that_are_not_area_dot_verb(string action)
    {
        Assert.Throws<InvalidAuditEventException>(() => AuditExamples.Create(action: action));
    }

    [Fact]
    public void Create_rejects_an_action_that_is_too_long()
    {
        var action = "area." + new string('a', AuditEvent.MaxActionLength);

        Assert.Throws<InvalidAuditEventException>(() => AuditExamples.Create(action: action));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_requires_a_correlation_id(string correlationId)
    {
        Assert.Throws<InvalidAuditEventException>(() => AuditExamples.Create(correlationId: correlationId));
    }

    [Fact]
    public void Create_rejects_a_correlation_id_that_is_too_long_or_has_control_characters()
    {
        Assert.Throws<InvalidAuditEventException>(
            () => AuditExamples.Create(correlationId: new string('a', AuditEvent.MaxIdentifierLength + 1)));
        Assert.Throws<InvalidAuditEventException>(() => AuditExamples.Create(correlationId: "req\n0001"));
    }

    [Fact]
    public void Create_allows_no_actor_but_not_a_blank_one()
    {
        Assert.Null(AuditExamples.Create(actorId: null).ActorId);
        Assert.Throws<InvalidAuditEventException>(() => AuditExamples.Create(actorId: "  "));
    }

    [Fact]
    public void Create_keeps_an_actor_id_that_is_not_a_uuid()
    {
        Assert.Equal("operator-2", AuditExamples.Create(actorId: "operator-2").ActorId);
    }

    [Fact]
    public void Create_rejects_empty_project_and_instance_ids()
    {
        Assert.Throws<InvalidAuditEventException>(() => AuditExamples.Create(projectId: Guid.Empty));
        Assert.Throws<InvalidAuditEventException>(() => AuditExamples.Create(instanceId: Guid.Empty));
    }

    [Fact]
    public void A_succeeded_event_cannot_have_a_reason()
    {
        Assert.Throws<InvalidAuditEventException>(
            () => AuditExamples.Create(outcome: AuditOutcome.Succeeded, reason: "FORBIDDEN"));
    }

    [Theory]
    [InlineData(AuditOutcome.Denied)]
    [InlineData(AuditOutcome.Failed)]
    public void An_event_that_did_not_succeed_needs_a_reason(AuditOutcome outcome)
    {
        Assert.Throws<InvalidAuditEventException>(() => AuditExamples.Create(outcome: outcome, reason: null));
        Assert.Equal("FORBIDDEN", AuditExamples.Create(outcome: outcome, reason: "FORBIDDEN").Reason);
    }

    [Theory]
    [InlineData("forbidden")]
    [InlineData("Forbidden")]
    [InlineData("NOT A CODE")]
    [InlineData("The user has no permission")]
    [InlineData("1FORBIDDEN")]
    public void A_reason_must_be_an_uppercase_code_not_free_text(string reason)
    {
        Assert.Throws<InvalidAuditEventException>(
            () => AuditExamples.Create(outcome: AuditOutcome.Denied, reason: reason));
    }

    [Theory]
    [InlineData("FORBIDDEN")]
    [InlineData("PROJECT_VERSION_CONFLICT")]
    [InlineData("DEPENDENCY_UNAVAILABLE")]
    public void A_reason_accepts_stable_error_codes(string reason)
    {
        Assert.Equal(reason, AuditExamples.Create(outcome: AuditOutcome.Failed, reason: reason).Reason);
    }

    [Theory]
    [InlineData("{\"threshold\":85}")]
    [InlineData("\"RUNNING\"")]
    [InlineData("42")]
    [InlineData("[1,2,3]")]
    public void States_accept_json_text(string json)
    {
        var auditEvent = AuditExamples.Create(previousState: json, newState: json);

        Assert.Equal(json, auditEvent.PreviousState);
        Assert.Equal(json, auditEvent.NewState);
    }

    [Theory]
    [InlineData("{bad")]
    [InlineData("RUNNING")]
    [InlineData("{\"a\":1,}")]
    [InlineData("   ")]
    [InlineData("")]
    public void States_reject_text_that_is_not_json(string state)
    {
        Assert.Throws<InvalidAuditEventException>(() => AuditExamples.Create(previousState: state));
        Assert.Throws<InvalidAuditEventException>(() => AuditExamples.Create(newState: state));
    }

    [Fact]
    public void Create_rejects_a_version_that_is_too_long()
    {
        Assert.Throws<InvalidAuditEventException>(
            () => AuditExamples.Create(version: new string('1', AuditEvent.MaxVersionLength + 1)));
    }
}

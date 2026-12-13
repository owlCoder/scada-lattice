using ScadaLattice.Application.Projects;
using ScadaLattice.Domain.Audit;
using ScadaLattice.Infrastructure.AuditRepository;
using Xunit;

namespace ScadaLattice.AuditTests.Writing;

public sealed class ProjectAuditPortAdapterTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 8, 12, 0, 0, TimeSpan.Zero);

    private sealed class RecordingRepository : IAuditEventRepository
    {
        public List<AuditEvent> Events { get; } = new();
        public Exception? FailWith { get; set; }

        public Task AppendAsync(AuditEvent auditEvent, CancellationToken cancellationToken = default)
        {
            if (FailWith is not null)
            {
                throw FailWith;
            }

            Events.Add(auditEvent);
            return Task.CompletedTask;
        }

        public Task<AuditEventPage> QueryAsync(AuditEventQuery query, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();
    }

    private static ProjectAuditEvent Event(
        string outcome = "SUCCEEDED",
        string? reason = null,
        Guid? resourceId = null,
        string? actorId = "operator-2",
        string action = "project.create",
        string correlationId = "req-0019") =>
        new(Guid.NewGuid(), Now, actorId, action, resourceId, outcome, reason, correlationId);

    [Fact]
    public async Task Succeeded_event_is_stored_as_a_configuration_event_with_every_field()
    {
        var repository = new RecordingRepository();
        var adapter = new ProjectAuditPortAdapter(repository);
        var projectId = Guid.NewGuid();
        var source = Event(resourceId: projectId);

        await adapter.WriteAsync(source);

        var stored = Assert.Single(repository.Events);
        Assert.Equal(source.EventId, stored.Id);
        Assert.Equal(Now, stored.OccurredAt);
        Assert.Equal(AuditCategory.Configuration, stored.Category);
        Assert.Equal("project.create", stored.Action);
        Assert.Equal(AuditOutcome.Succeeded, stored.Outcome);
        Assert.Equal("operator-2", stored.ActorId);
        Assert.Equal(projectId, stored.ProjectId);
        Assert.Equal(projectId.ToString("D"), stored.ResourceId);
        Assert.Equal("req-0019", stored.CorrelationId);
        Assert.Null(stored.Reason);
    }

    [Theory]
    [InlineData("DENIED", AuditOutcome.Denied, "FORBIDDEN")]
    [InlineData("FAILED", AuditOutcome.Failed, "PROJECT_VERSION_CONFLICT")]
    public async Task Denied_and_failed_events_keep_outcome_and_reason(
        string outcome, AuditOutcome expected, string reason)
    {
        var repository = new RecordingRepository();
        var adapter = new ProjectAuditPortAdapter(repository);

        await adapter.WriteAsync(Event(outcome: outcome, reason: reason));

        var stored = Assert.Single(repository.Events);
        Assert.Equal(expected, stored.Outcome);
        Assert.Equal(reason, stored.Reason);
    }

    [Fact]
    public async Task Event_without_project_or_actor_is_stored_with_nulls()
    {
        var repository = new RecordingRepository();
        var adapter = new ProjectAuditPortAdapter(repository);

        await adapter.WriteAsync(Event(outcome: "DENIED", reason: "UNAUTHENTICATED", actorId: null, resourceId: null));

        var stored = Assert.Single(repository.Events);
        Assert.Null(stored.ActorId);
        Assert.Null(stored.ProjectId);
        Assert.Null(stored.ResourceId);
    }

    [Theory]
    [InlineData("succeeded")]
    [InlineData("OK")]
    [InlineData("")]
    public async Task Unknown_outcome_is_rejected_and_nothing_is_stored(string outcome)
    {
        var repository = new RecordingRepository();
        var adapter = new ProjectAuditPortAdapter(repository);

        await Assert.ThrowsAsync<InvalidAuditEventException>(
            () => adapter.WriteAsync(Event(outcome: outcome, reason: "FORBIDDEN")));

        Assert.Empty(repository.Events);
    }

    [Theory]
    [InlineData("DENIED")]
    [InlineData("FAILED")]
    public async Task Denied_or_failed_without_reason_is_rejected(string outcome)
    {
        var repository = new RecordingRepository();
        var adapter = new ProjectAuditPortAdapter(repository);

        await Assert.ThrowsAsync<InvalidAuditEventException>(() => adapter.WriteAsync(Event(outcome: outcome)));

        Assert.Empty(repository.Events);
    }

    [Fact]
    public async Task Reason_that_is_a_sentence_is_rejected()
    {
        var repository = new RecordingRepository();
        var adapter = new ProjectAuditPortAdapter(repository);

        await Assert.ThrowsAsync<InvalidAuditEventException>(
            () => adapter.WriteAsync(Event(outcome: "DENIED", reason: "User has no permission")));

        Assert.Empty(repository.Events);
    }

    [Fact]
    public async Task Succeeded_with_a_reason_is_rejected()
    {
        var repository = new RecordingRepository();
        var adapter = new ProjectAuditPortAdapter(repository);

        await Assert.ThrowsAsync<InvalidAuditEventException>(() => adapter.WriteAsync(Event(reason: "FORBIDDEN")));

        Assert.Empty(repository.Events);
    }

    [Fact]
    public async Task Non_utc_time_is_rejected()
    {
        var repository = new RecordingRepository();
        var adapter = new ProjectAuditPortAdapter(repository);
        var local = Event() with { OccurredAt = new DateTimeOffset(2026, 10, 8, 14, 0, 0, TimeSpan.FromHours(2)) };

        await Assert.ThrowsAsync<InvalidAuditEventException>(() => adapter.WriteAsync(local));

        Assert.Empty(repository.Events);
    }

    [Fact]
    public async Task Storage_failure_is_reported_to_the_caller()
    {
        var repository = new RecordingRepository { FailWith = new InvalidOperationException("store down") };
        var adapter = new ProjectAuditPortAdapter(repository);

        await Assert.ThrowsAsync<InvalidOperationException>(() => adapter.WriteAsync(Event()));
    }

    [Fact]
    public async Task Null_event_is_rejected()
    {
        var adapter = new ProjectAuditPortAdapter(new RecordingRepository());

        await Assert.ThrowsAsync<ArgumentNullException>(() => adapter.WriteAsync(null!));
    }
}
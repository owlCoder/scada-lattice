using System.Text.Json;
using ScadaLattice.Application.Simulators.Lifecycle;
using ScadaLattice.Domain.Audit;
using ScadaLattice.Infrastructure.AuditRepository;
using Xunit;

namespace ScadaLattice.AuditTests.Writing;

public sealed class LifecycleAuditPortAdapterTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 8, 12, 0, 0, TimeSpan.Zero);

    private static LifecycleAuditEvent Event(
        string outcome = "SUCCEEDED",
        string? reason = null,
        string? actorId = "operator-2",
        string? previousState = "READY",
        string? newState = "RUNNING",
        int? previousVersion = 1,
        int? newVersion = 2) =>
        new(Guid.NewGuid(), Now, actorId, Guid.NewGuid(), Guid.NewGuid(),
            LifecycleAuditActions.Start, outcome, reason, "req-0019",
            previousState, newState, previousVersion, newVersion);

    [Fact]
    public async Task Succeeded_event_is_stored_as_a_process_event_with_states_as_json()
    {
        var repository = new RecordingAuditRepository();
        var source = Event();

        await new LifecycleAuditPortAdapter(repository).WriteAsync(source);

        var stored = Assert.Single(repository.Events);
        Assert.Equal(source.EventId, stored.Id);
        Assert.Equal(AuditCategory.Process, stored.Category);
        Assert.Equal("instance.start", stored.Action);
        Assert.Equal(AuditOutcome.Succeeded, stored.Outcome);
        Assert.Equal(source.ProjectId, stored.ProjectId);
        Assert.Equal(source.InstanceId, stored.InstanceId);
        Assert.Equal(source.InstanceId.ToString("D"), stored.ResourceId);
        Assert.Equal("req-0019", stored.CorrelationId);

        using var previous = JsonDocument.Parse(stored.PreviousState!);
        Assert.Equal("READY", previous.RootElement.GetProperty("state").GetString());
        Assert.Equal(1, previous.RootElement.GetProperty("stateVersion").GetInt32());
        using var next = JsonDocument.Parse(stored.NewState!);
        Assert.Equal("RUNNING", next.RootElement.GetProperty("state").GetString());
        Assert.Equal(2, next.RootElement.GetProperty("stateVersion").GetInt32());
    }

    [Fact]
    public async Task Denied_event_without_actor_and_states_is_stored()
    {
        var repository = new RecordingAuditRepository();

        await new LifecycleAuditPortAdapter(repository).WriteAsync(
            Event("DENIED", "UNAUTHENTICATED", actorId: null,
                previousState: null, newState: null, previousVersion: null, newVersion: null));

        var stored = Assert.Single(repository.Events);
        Assert.Equal(AuditOutcome.Denied, stored.Outcome);
        Assert.Equal("UNAUTHENTICATED", stored.Reason);
        Assert.Null(stored.ActorId);
        Assert.Null(stored.PreviousState);
        Assert.Null(stored.NewState);
    }

    [Fact]
    public async Task Failed_event_keeps_the_reason_code()
    {
        var repository = new RecordingAuditRepository();

        await new LifecycleAuditPortAdapter(repository).WriteAsync(
            Event("FAILED", "STATE_CONFLICT", newState: null, newVersion: null));

        var stored = Assert.Single(repository.Events);
        Assert.Equal(AuditOutcome.Failed, stored.Outcome);
        Assert.Equal("STATE_CONFLICT", stored.Reason);
    }

    [Theory]
    [InlineData("succeeded", null)]
    [InlineData("OK", null)]
    [InlineData("DENIED", null)]
    [InlineData("FAILED", "Not allowed in this state")]
    public async Task Invalid_outcome_or_reason_is_rejected_and_nothing_is_stored(string outcome, string? reason)
    {
        var repository = new RecordingAuditRepository();

        await Assert.ThrowsAsync<InvalidAuditEventException>(
            () => new LifecycleAuditPortAdapter(repository).WriteAsync(Event(outcome, reason)));

        Assert.Empty(repository.Events);
    }

    [Fact]
    public async Task Storage_failure_is_reported_to_the_caller()
    {
        var repository = new RecordingAuditRepository { FailWith = new InvalidOperationException("store down") };

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => new LifecycleAuditPortAdapter(repository).WriteAsync(Event()));
    }
}
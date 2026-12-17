using System.Text.Json;
using ScadaLattice.Application.Commands;
using ScadaLattice.Domain.Audit;
using ScadaLattice.Infrastructure.AuditRepository;
using Xunit;

namespace ScadaLattice.AuditTests.Writing;

public sealed class CommandAuditPortAdapterTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 8, 12, 0, 0, TimeSpan.Zero);

    private static CommandAuditEvent Event(
        string outcome = "SUCCEEDED",
        string? reason = null,
        string? actorId = "operator-2",
        Guid? executionId = null,
        string? commandId = "set_pump",
        int? previousVersion = 4,
        int? newVersion = 5) =>
        new(Guid.NewGuid(), Now, actorId, Guid.NewGuid(), Guid.NewGuid(),
            executionId, commandId, outcome, reason, "req-0019", previousVersion, newVersion);

    [Fact]
    public async Task Succeeded_command_is_stored_as_command_execute_with_the_execution_id_as_resource()
    {
        var repository = new RecordingAuditRepository();
        var executionId = Guid.NewGuid();
        var source = Event(executionId: executionId);

        await new CommandAuditPortAdapter(repository).WriteAsync(source);

        var stored = Assert.Single(repository.Events);
        Assert.Equal(source.EventId, stored.Id);
        Assert.Equal(AuditCategory.Process, stored.Category);
        Assert.Equal("command.execute", stored.Action);
        Assert.Equal(AuditOutcome.Succeeded, stored.Outcome);
        Assert.Equal(source.ProjectId, stored.ProjectId);
        Assert.Equal(source.InstanceId, stored.InstanceId);
        Assert.Equal(executionId.ToString("D"), stored.ResourceId);
        Assert.Equal("req-0019", stored.CorrelationId);

        using var previous = JsonDocument.Parse(stored.PreviousState!);
        Assert.Equal(4, previous.RootElement.GetProperty("stateVersion").GetInt32());
        using var next = JsonDocument.Parse(stored.NewState!);
        Assert.Equal(5, next.RootElement.GetProperty("stateVersion").GetInt32());
    }

    [Fact]
    public async Task Command_id_is_the_resource_when_no_execution_was_recorded()
    {
        var repository = new RecordingAuditRepository();

        await new CommandAuditPortAdapter(repository).WriteAsync(
            Event("DENIED", "FORBIDDEN", executionId: null, newVersion: null));

        var stored = Assert.Single(repository.Events);
        Assert.Equal("set_pump", stored.ResourceId);
        Assert.Equal(AuditOutcome.Denied, stored.Outcome);
        Assert.Equal("FORBIDDEN", stored.Reason);
        Assert.Null(stored.NewState);
    }

    [Fact]
    public async Task Unauthenticated_attempt_without_any_ids_is_stored()
    {
        var repository = new RecordingAuditRepository();

        await new CommandAuditPortAdapter(repository).WriteAsync(
            Event("DENIED", "UNAUTHENTICATED", actorId: null, commandId: null,
                previousVersion: null, newVersion: null));

        var stored = Assert.Single(repository.Events);
        Assert.Null(stored.ActorId);
        Assert.Null(stored.ResourceId);
        Assert.Null(stored.PreviousState);
    }

    [Theory]
    [InlineData("succeeded", null)]
    [InlineData("REJECTED", null)]
    [InlineData("FAILED", null)]
    [InlineData("DENIED", "No permission")]
    public async Task Invalid_outcome_or_reason_is_rejected_and_nothing_is_stored(string outcome, string? reason)
    {
        var repository = new RecordingAuditRepository();

        await Assert.ThrowsAsync<InvalidAuditEventException>(
            () => new CommandAuditPortAdapter(repository).WriteAsync(Event(outcome, reason)));

        Assert.Empty(repository.Events);
    }

    [Fact]
    public async Task Storage_failure_is_reported_to_the_caller()
    {
        var repository = new RecordingAuditRepository { FailWith = new InvalidOperationException("store down") };

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => new CommandAuditPortAdapter(repository).WriteAsync(Event()));
    }
}
using System.Text.Json;
using ScadaLattice.Application.HMI;
using ScadaLattice.Domain.Audit;
using ScadaLattice.Infrastructure.AuditRepository;
using Xunit;

namespace ScadaLattice.AuditTests.Writing;

public sealed class HmiAuditPortAdapterTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 8, 12, 0, 0, TimeSpan.Zero);

    private static HmiAuditEvent Event(
        AuditOutcome outcome = AuditOutcome.Succeeded,
        string? reason = null,
        string actorId = "engineer-1",
        Guid? resourceId = null,
        IReadOnlyDictionary<string, string>? details = null) =>
        new(Guid.NewGuid(), Now, actorId, "screen.save", Guid.NewGuid(), resourceId,
            outcome, reason, "req-0019", details);

    [Fact]
    public async Task Succeeded_event_is_stored_as_a_configuration_event()
    {
        var repository = new RecordingAuditRepository();
        var screenId = Guid.NewGuid();
        var source = Event(resourceId: screenId);

        await new HmiAuditPortAdapter(repository).WriteAsync(source);

        var stored = Assert.Single(repository.Events);
        Assert.Equal(source.EventId, stored.Id);
        Assert.Equal(AuditCategory.Configuration, stored.Category);
        Assert.Equal("screen.save", stored.Action);
        Assert.Equal(AuditOutcome.Succeeded, stored.Outcome);
        Assert.Equal("engineer-1", stored.ActorId);
        Assert.Equal(source.ProjectId, stored.ProjectId);
        Assert.Equal(screenId.ToString("D"), stored.ResourceId);
        Assert.Null(stored.NewState);
    }

    [Fact]
    public async Task Empty_actor_is_stored_as_no_actor()
    {
        var repository = new RecordingAuditRepository();

        await new HmiAuditPortAdapter(repository).WriteAsync(
            Event(AuditOutcome.Denied, "UNAUTHENTICATED", actorId: ""));

        var stored = Assert.Single(repository.Events);
        Assert.Null(stored.ActorId);
        Assert.Null(stored.ResourceId);
    }

    [Fact]
    public async Task Details_are_stored_as_json_in_the_new_state()
    {
        var repository = new RecordingAuditRepository();
        var details = new Dictionary<string, string> { ["editVersion"] = "3" };

        await new HmiAuditPortAdapter(repository).WriteAsync(Event(details: details));

        var stored = Assert.Single(repository.Events);
        using var json = JsonDocument.Parse(stored.NewState!);
        Assert.Equal("3", json.RootElement.GetProperty("editVersion").GetString());
    }

    [Theory]
    [InlineData(AuditOutcome.Denied)]
    [InlineData(AuditOutcome.Failed)]
    public async Task Denied_or_failed_without_reason_is_rejected(AuditOutcome outcome)
    {
        var repository = new RecordingAuditRepository();

        await Assert.ThrowsAsync<InvalidAuditEventException>(
            () => new HmiAuditPortAdapter(repository).WriteAsync(Event(outcome)));

        Assert.Empty(repository.Events);
    }

    [Fact]
    public async Task Storage_failure_is_reported_to_the_caller()
    {
        var repository = new RecordingAuditRepository { FailWith = new InvalidOperationException("store down") };

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => new HmiAuditPortAdapter(repository).WriteAsync(Event()));
    }
}
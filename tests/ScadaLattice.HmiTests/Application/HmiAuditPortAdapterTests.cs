using System.Text.Json;
using ScadaLattice.Application.HMI;
using ScadaLattice.Domain.Audit;
using ScadaLattice.Infrastructure.HMI.Audit;

namespace ScadaLattice.HmiTests.Application;

public sealed class HmiAuditPortAdapterTests
{
    [Fact]
    public async Task Maps_project_screen_and_edit_versions_to_domain_audit_event()
    {
        var repository = new TestAuditEventRepository();
        var adapter = new HmiAuditPortAdapter(repository);
        var projectId = Guid.NewGuid();
        var screenId = Guid.NewGuid();
        var auditEvent = new HmiAuditEvent(
            Guid.NewGuid(),
            new DateTimeOffset(2026, 12, 10, 12, 0, 0, TimeSpan.Zero),
            "engineer-1",
            "screen.save_draft",
            projectId,
            screenId,
            AuditOutcome.Succeeded,
            null,
            "correlation-1",
            new Dictionary<string, string>
            {
                ["projectId"] = projectId.ToString("D"),
                ["previousEditVersion"] = "4",
                ["newEditVersion"] = "5"
            });

        await adapter.WriteAsync(auditEvent);

        var stored = Assert.Single(repository.Events);
        Assert.Equal(projectId, stored.ProjectId);
        Assert.Equal(screenId.ToString("D"), stored.ResourceId);
        Assert.Equal(AuditOutcome.Succeeded, stored.Outcome);
        Assert.Equal(JsonSerializer.Serialize("editVersion=4"), stored.PreviousState);
        Assert.Equal(JsonSerializer.Serialize("editVersion=5"), stored.NewState);
        Assert.Equal("5", stored.Version);
        Assert.Equal("correlation-1", stored.CorrelationId);
    }

    [Fact]
    public async Task Rejects_invalid_edit_version_detail_before_appending()
    {
        var repository = new TestAuditEventRepository();
        var adapter = new HmiAuditPortAdapter(repository);
        var auditEvent = new HmiAuditEvent(
            Guid.NewGuid(),
            new DateTimeOffset(2026, 12, 10, 12, 0, 0, TimeSpan.Zero),
            "engineer-1",
            "screen.save_draft",
            Guid.NewGuid(),
            Guid.NewGuid(),
            AuditOutcome.Succeeded,
            null,
            "correlation-1",
            new Dictionary<string, string>
            {
                ["previousEditVersion"] = "1",
                ["newEditVersion"] = "invalid"
            });

        await Assert.ThrowsAsync<InvalidAuditEventException>(() => adapter.WriteAsync(auditEvent));

        Assert.Empty(repository.Events);
    }

    private sealed class TestAuditEventRepository : IAuditEventRepository
    {
        public List<AuditEvent> Events { get; } = new();

        public Task AppendAsync(AuditEvent auditEvent, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Events.Add(auditEvent);
            return Task.CompletedTask;
        }

        public Task<AuditEventPage> QueryAsync(
            AuditEventQuery query,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }
}

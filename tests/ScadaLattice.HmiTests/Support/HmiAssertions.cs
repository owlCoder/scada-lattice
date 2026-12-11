using System.Text.Json;
using ScadaLattice.Application.HMI;
using ScadaLattice.Domain.Audit;

namespace ScadaLattice.HmiTests.Support;

public static class HmiAssertions
{
    public static void AssertDenied(FakeHmiAuditPort audit, string reason)
    {
        var eventRecord = Assert.Single(audit.Events);
        Assert.Equal(AuditOutcome.Denied, eventRecord.Outcome);
        Assert.Equal(reason, eventRecord.Reason);
        Assert.Equal(HmiTestContext.CorrelationId, eventRecord.CorrelationId);
    }

    public static void AssertFailed(FakeHmiAuditPort audit, string reason)
    {
        var eventRecord = Assert.Single(audit.Events);
        Assert.Equal(AuditOutcome.Failed, eventRecord.Outcome);
        Assert.Equal(reason, eventRecord.Reason);
    }

    public static void AssertSucceeded(
        HmiAuditEvent eventRecord,
        string action,
        int previousEditVersion,
        int newEditVersion)
    {
        Assert.Equal(AuditOutcome.Succeeded, eventRecord.Outcome);
        Assert.Equal(action, eventRecord.Action);
        Assert.Equal(HmiTestContext.CorrelationId, eventRecord.CorrelationId);
        Assert.Equal(HmiTestContext.ProjectId.ToString("D"), eventRecord.Details!["projectId"]);
        Assert.Equal(previousEditVersion.ToString(), eventRecord.Details["previousEditVersion"]);
        Assert.Equal(newEditVersion.ToString(), eventRecord.Details["newEditVersion"]);
    }

    public static async Task<string> CaptureStateAsync(
        HmiTestContext context,
        Guid projectId,
        Guid screenId)
    {
        var screen = await context.Repository.GetScreenAsync(projectId, screenId);
        Assert.NotNull(screen);
        return JsonSerializer.Serialize(new
        {
            screen.EditVersion,
            Versions = screen.Versions.Select(version => new
            {
                version.VersionNumber,
                version.State,
                Definition = JsonSerializer.Serialize(version.Definition)
            })
        });
    }
}

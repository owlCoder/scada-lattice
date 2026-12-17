using ScadaLattice.Application.Exceptions;
using ScadaLattice.Application.HMI;
using ScadaLattice.Application.HMI.Commands;
using ScadaLattice.Application.HMI.Queries;
using ScadaLattice.Domain.Audit;
using ScadaLattice.Domain.HMI;
using ScadaLattice.Domain.HMI.Exceptions;
using ScadaLattice.HmiTests.Support;

namespace ScadaLattice.HmiTests.Application;

public sealed class SaveScreenDraftHandlerTests
{
    [Fact]
    public async Task SaveScreenDraft_audit_failure_after_commit_keeps_update_and_propagates()
    {
        var context = new HmiTestContext(HmiTestContext.ProjectId, ProjectRole.Engineer)
        {
            AuditFailure = new IOException("audit unavailable")
        };
        var screenId = await HmiTestData.AddScreenAsync(context, HmiTestContext.ProjectId, "Draft");

        await Assert.ThrowsAsync<IOException>(() =>
            context.SaveDraft.HandleAsync(
                HmiTestData.SaveCommand(HmiTestContext.ProjectId, screenId, 1, HmiTestData.DefinitionWithElement("committed"))));

        var screen = await context.Repository.GetScreenAsync(HmiTestContext.ProjectId, screenId);
        Assert.NotNull(screen);
        Assert.Equal(2, screen.EditVersion);
        Assert.Equal("committed", Assert.Single(screen.Draft!.Definition.Elements).ElementId);
        Assert.Empty(context.Audit.Events);
    }

    [Fact]
    public async Task SaveScreenDraft_non_member_is_not_found_and_state_is_unchanged()
    {
        var context = new HmiTestContext(HmiTestContext.ProjectId);
        var screenId = await HmiTestData.AddScreenAsync(context, HmiTestContext.ProjectId, "Draft");
        var before = await HmiAssertions.CaptureStateAsync(context, HmiTestContext.ProjectId, screenId);

        await Assert.ThrowsAsync<NotFoundException>(() =>
            context.SaveDraft.HandleAsync(HmiTestData.SaveCommand(HmiTestContext.ProjectId, screenId, 1)));

        HmiAssertions.AssertDenied(context.Audit, NotFoundException.ErrorCode);
        Assert.Equal(before, await HmiAssertions.CaptureStateAsync(context, HmiTestContext.ProjectId, screenId));
    }

    [Fact]
    public async Task SaveScreenDraft_viewer_is_forbidden_with_denied_audit()
    {
        var context = new HmiTestContext(HmiTestContext.ProjectId, ProjectRole.Viewer);
        var screenId = await HmiTestData.AddScreenAsync(context, HmiTestContext.ProjectId, "Draft");
        var before = await HmiAssertions.CaptureStateAsync(context, HmiTestContext.ProjectId, screenId);

        await Assert.ThrowsAsync<ForbiddenException>(() =>
            context.SaveDraft.HandleAsync(HmiTestData.SaveCommand(HmiTestContext.ProjectId, screenId, 1)));

        HmiAssertions.AssertDenied(context.Audit, ForbiddenException.ErrorCode);
        Assert.Equal(before, await HmiAssertions.CaptureStateAsync(context, HmiTestContext.ProjectId, screenId));
    }

    [Fact]
    public async Task SaveScreenDraft_screen_from_another_project_is_not_found()
    {
        var otherProjectId = Guid.NewGuid();
        var context = new HmiTestContext(HmiTestContext.ProjectId, ProjectRole.Engineer);
        var screenId = await HmiTestData.AddScreenAsync(context, otherProjectId, "Private");
        var before = await HmiAssertions.CaptureStateAsync(context, otherProjectId, screenId);

        await Assert.ThrowsAsync<NotFoundException>(() =>
            context.SaveDraft.HandleAsync(HmiTestData.SaveCommand(HmiTestContext.ProjectId, screenId, 1)));

        Assert.Empty(context.Audit.Events);
        Assert.Equal(before, await HmiAssertions.CaptureStateAsync(context, otherProjectId, screenId));
    }

    [Fact]
    public async Task SaveScreenDraft_updates_draft_and_audits_versions()
    {
        var context = new HmiTestContext(HmiTestContext.ProjectId, ProjectRole.Engineer);
        var screenId = await HmiTestData.AddScreenAsync(context, HmiTestContext.ProjectId, "Draft");

        var result = await context.SaveDraft.HandleAsync(
            HmiTestData.SaveCommand(HmiTestContext.ProjectId, screenId, 1, HmiTestData.DefinitionWithElement("updated")));

        Assert.Equal(2, result.EditVersion);
        Assert.Equal(1, result.VersionNumber);
        Assert.Single(context.Audit.Events);
        HmiAssertions.AssertSucceeded(context.Audit.Events[0], "screen.save_draft", 1, 2);
        var saved = await context.Repository.GetScreenAsync(HmiTestContext.ProjectId, screenId);
        Assert.Equal("updated", Assert.Single(saved!.Draft!.Definition.Elements).ElementId);
    }

    [Fact]
    public async Task SaveScreenDraft_stale_version_is_failed_without_state_change()
    {
        var context = new HmiTestContext(HmiTestContext.ProjectId, ProjectRole.Engineer);
        var screenId = await HmiTestData.AddScreenAsync(context, HmiTestContext.ProjectId, "Draft", withDraft: true);
        var before = await HmiAssertions.CaptureStateAsync(context, HmiTestContext.ProjectId, screenId);

        await Assert.ThrowsAsync<ScreenVersionConflictException>(() =>
            context.SaveDraft.HandleAsync(
                HmiTestData.SaveCommand(HmiTestContext.ProjectId, screenId, 1, HmiTestData.DefinitionWithElement("new"))));

        HmiAssertions.AssertFailed(context.Audit, "CONFLICT");
        Assert.Equal(before, await HmiAssertions.CaptureStateAsync(context, HmiTestContext.ProjectId, screenId));
    }

    [Fact]
    public async Task SaveScreenDraft_invalid_definition_is_failed_without_state_change()
    {
        var context = new HmiTestContext(HmiTestContext.ProjectId, ProjectRole.Engineer);
        var screenId = await HmiTestData.AddScreenAsync(context, HmiTestContext.ProjectId, "Draft");
        var before = await HmiAssertions.CaptureStateAsync(context, HmiTestContext.ProjectId, screenId);
        var invalidDefinition = new ScreenDefinition
        {
            SchemaVersion = "unsupported",
            Elements = new List<ScreenElement>()
        };

        await Assert.ThrowsAsync<InvalidScreenDefinitionException>(() =>
            context.SaveDraft.HandleAsync(HmiTestData.SaveCommand(HmiTestContext.ProjectId, screenId, 1, invalidDefinition)));

        HmiAssertions.AssertFailed(context.Audit, "VALIDATION_ERROR");
        Assert.Equal(before, await HmiAssertions.CaptureStateAsync(context, HmiTestContext.ProjectId, screenId));
    }
}

using ScadaLattice.Application.Exceptions;
using ScadaLattice.Application.HMI;
using ScadaLattice.Application.HMI.Commands;
using ScadaLattice.Application.HMI.Queries;
using ScadaLattice.Domain.Audit;
using ScadaLattice.Domain.HMI;
using ScadaLattice.Domain.HMI.Exceptions;
using ScadaLattice.HmiTests.Support;

namespace ScadaLattice.HmiTests.Application;

public sealed class PublishScreenHandlerTests
{
    [Fact]
    public async Task PublishScreen_non_member_is_not_found_and_audited()
    {
        var context = new HmiTestContext(HmiTestContext.ProjectId);
        var screenId = await HmiTestData.AddScreenAsync(context, HmiTestContext.ProjectId, "Draft", withDraft: true);

        await Assert.ThrowsAsync<NotFoundException>(() =>
            context.Publish.HandleAsync(HmiTestData.PublishCommand(HmiTestContext.ProjectId, screenId, 2)));

        HmiAssertions.AssertDenied(context.Audit, NotFoundException.ErrorCode);
    }

    [Fact]
    public async Task PublishScreen_viewer_is_forbidden_and_state_is_unchanged()
    {
        var context = new HmiTestContext(HmiTestContext.ProjectId, ProjectRole.Viewer);
        var screenId = await HmiTestData.AddScreenAsync(context, HmiTestContext.ProjectId, "Draft", withDraft: true);
        var before = await HmiAssertions.CaptureStateAsync(context, HmiTestContext.ProjectId, screenId);

        await Assert.ThrowsAsync<ForbiddenException>(() =>
            context.Publish.HandleAsync(HmiTestData.PublishCommand(HmiTestContext.ProjectId, screenId, 2)));

        HmiAssertions.AssertDenied(context.Audit, ForbiddenException.ErrorCode);
        Assert.Equal(before, await HmiAssertions.CaptureStateAsync(context, HmiTestContext.ProjectId, screenId));
    }

    [Fact]
    public async Task PublishScreen_screen_from_another_project_is_not_found()
    {
        var context = new HmiTestContext(HmiTestContext.ProjectId, ProjectRole.Engineer);
        var screenId = await HmiTestData.AddScreenAsync(context, Guid.NewGuid(), "Private", withDraft: true);

        await Assert.ThrowsAsync<NotFoundException>(() =>
            context.Publish.HandleAsync(HmiTestData.PublishCommand(HmiTestContext.ProjectId, screenId, 2)));

        Assert.Empty(context.Audit.Events);
    }

    [Fact]
    public async Task PublishScreen_publishes_draft_and_audits_versions()
    {
        var context = new HmiTestContext(HmiTestContext.ProjectId, ProjectRole.Engineer);
        var screenId = await HmiTestData.AddScreenAsync(context, HmiTestContext.ProjectId, "Draft", withDraft: true);

        var result = await context.Publish.HandleAsync(HmiTestData.PublishCommand(HmiTestContext.ProjectId, screenId, 2));

        Assert.Equal(3, result.EditVersion);
        Assert.Single(context.Audit.Events);
        HmiAssertions.AssertSucceeded(context.Audit.Events[0], "screen.publish", 2, 3);
        var screen = await context.Repository.GetScreenAsync(HmiTestContext.ProjectId, screenId);
        Assert.Equal(ScreenState.Published, screen!.Published!.State);
    }

    [Fact]
    public async Task PublishScreen_stale_version_is_failed_without_state_change()
    {
        var context = new HmiTestContext(HmiTestContext.ProjectId, ProjectRole.Engineer);
        var screenId = await HmiTestData.AddScreenAsync(context, HmiTestContext.ProjectId, "Draft", withDraft: true);
        var before = await HmiAssertions.CaptureStateAsync(context, HmiTestContext.ProjectId, screenId);

        await Assert.ThrowsAsync<ScreenVersionConflictException>(() =>
            context.Publish.HandleAsync(HmiTestData.PublishCommand(HmiTestContext.ProjectId, screenId, 1)));

        HmiAssertions.AssertFailed(context.Audit, "CONFLICT");
        Assert.Equal(before, await HmiAssertions.CaptureStateAsync(context, HmiTestContext.ProjectId, screenId));
    }

    [Fact]
    public async Task PublishScreen_invalid_binding_is_failed_without_state_change()
    {
        var context = new HmiTestContext(HmiTestContext.ProjectId, ProjectRole.Engineer);
        var screenId = await HmiTestData.AddScreenAsync(
            context, HmiTestContext.ProjectId, "Draft", withDraft: true, definition: HmiTestData.DefinitionWithMissingTag());
        var before = await HmiAssertions.CaptureStateAsync(context, HmiTestContext.ProjectId, screenId);

        await Assert.ThrowsAsync<InvalidScreenDefinitionException>(() =>
            context.Publish.HandleAsync(HmiTestData.PublishCommand(HmiTestContext.ProjectId, screenId, 2)));

        HmiAssertions.AssertFailed(context.Audit, "VALIDATION_ERROR");
        Assert.Equal(before, await HmiAssertions.CaptureStateAsync(context, HmiTestContext.ProjectId, screenId));
    }

    [Fact]
    public async Task PublishScreen_without_draft_is_failed_as_domain_rule()
    {
        var context = new HmiTestContext(HmiTestContext.ProjectId, ProjectRole.Engineer);
        var screenId = await HmiTestData.AddScreenAsync(context, HmiTestContext.ProjectId, "Empty");

        await Assert.ThrowsAsync<ScreenRuleViolationException>(() =>
            context.Publish.HandleAsync(HmiTestData.PublishCommand(HmiTestContext.ProjectId, screenId, 1)));

        HmiAssertions.AssertFailed(context.Audit, "DOMAIN_RULE");
    }
}

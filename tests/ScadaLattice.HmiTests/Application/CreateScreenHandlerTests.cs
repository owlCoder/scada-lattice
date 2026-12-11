using ScadaLattice.Application.Exceptions;
using ScadaLattice.Application.HMI;
using ScadaLattice.Application.HMI.Commands;
using ScadaLattice.Application.HMI.Queries;
using ScadaLattice.Domain.Audit;
using ScadaLattice.Domain.HMI;
using ScadaLattice.Domain.HMI.Exceptions;
using ScadaLattice.HmiTests.Support;

namespace ScadaLattice.HmiTests.Application;

public sealed class CreateScreenHandlerTests
{
    [Fact]
    public async Task CreateScreen_non_member_is_not_found_and_audited()
    {
        var context = new HmiTestContext(HmiTestContext.ProjectId);

        await Assert.ThrowsAsync<NotFoundException>(() =>
            context.CreateScreen.HandleAsync(HmiTestData.CreateCommand()));

        HmiAssertions.AssertDenied(context.Audit, NotFoundException.ErrorCode);
        Assert.Empty(await context.Repository.ListByProjectAsync(HmiTestContext.ProjectId));
    }

    [Fact]
    public async Task CreateScreen_viewer_is_forbidden_and_audited()
    {
        var context = new HmiTestContext(HmiTestContext.ProjectId, ProjectRole.Viewer);

        await Assert.ThrowsAsync<ForbiddenException>(() =>
            context.CreateScreen.HandleAsync(HmiTestData.CreateCommand()));

        HmiAssertions.AssertDenied(context.Audit, ForbiddenException.ErrorCode);
        Assert.Empty(await context.Repository.ListByProjectAsync(HmiTestContext.ProjectId));
    }

    [Fact]
    public async Task CreateScreen_creates_initial_draft_and_audits_version_change()
    {
        var context = new HmiTestContext(HmiTestContext.ProjectId, ProjectRole.Engineer);

        var result = await context.CreateScreen.HandleAsync(HmiTestData.CreateCommand());

        var screen = await context.Repository.GetScreenAsync(HmiTestContext.ProjectId, result.ScreenId);
        Assert.NotNull(screen);
        Assert.Equal(2, screen.EditVersion);
        Assert.Equal(ScreenDefinitionValidator.SupportedSchemaVersion, screen.Draft!.Definition.SchemaVersion);
        Assert.Empty(screen.Draft.Definition.Elements);
        Assert.Single(context.Audit.Events);
        HmiAssertions.AssertSucceeded(context.Audit.Events[0], "screen.create", 1, 2);
    }

    [Fact]
    public async Task CreateScreen_duplicate_name_is_failed_with_conflict_reason()
    {
        var context = new HmiTestContext(HmiTestContext.ProjectId, ProjectRole.Engineer);
        await HmiTestData.AddScreenAsync(context, HmiTestContext.ProjectId, "New screen");

        await Assert.ThrowsAsync<HmiDuplicateScreenNameException>(() =>
            context.CreateScreen.HandleAsync(HmiTestData.CreateCommand()));

        Assert.Single(context.Audit.Events);
        Assert.Equal(AuditOutcome.Failed, context.Audit.Events[0].Outcome);
        Assert.Equal("CONFLICT", context.Audit.Events[0].Reason);
        Assert.Single(await context.Repository.ListByProjectAsync(HmiTestContext.ProjectId));
    }
}

using ScadaLattice.Application.Exceptions;
using ScadaLattice.Application.HMI;
using ScadaLattice.Application.HMI.Commands;
using ScadaLattice.Application.HMI.Queries;
using ScadaLattice.Domain.Audit;
using ScadaLattice.Domain.HMI;
using ScadaLattice.Domain.HMI.Exceptions;
using ScadaLattice.HmiTests.Support;

namespace ScadaLattice.HmiTests.Application;

public sealed class GetScreenForEditHandlerTests
{
    [Fact]
    public async Task GetScreenForEdit_non_member_is_not_found_and_audited()
    {
        var context = new HmiTestContext(HmiTestContext.ProjectId);
        var screenId = await HmiTestData.AddScreenAsync(context, HmiTestContext.ProjectId, "Draft");

        await Assert.ThrowsAsync<NotFoundException>(() =>
            context.GetForEdit.HandleAsync(HmiTestData.EditQuery(HmiTestContext.ProjectId, screenId)));

        HmiAssertions.AssertDenied(context.Audit, NotFoundException.ErrorCode);
    }

    [Fact]
    public async Task GetScreenForEdit_viewer_is_forbidden_and_audited()
    {
        var context = new HmiTestContext(HmiTestContext.ProjectId, ProjectRole.Viewer);
        var screenId = await HmiTestData.AddScreenAsync(context, HmiTestContext.ProjectId, "Draft");

        await Assert.ThrowsAsync<ForbiddenException>(() =>
            context.GetForEdit.HandleAsync(HmiTestData.EditQuery(HmiTestContext.ProjectId, screenId)));

        HmiAssertions.AssertDenied(context.Audit, ForbiddenException.ErrorCode);
    }

    [Fact]
    public async Task GetScreenForEdit_screen_from_another_project_is_not_found()
    {
        var context = new HmiTestContext(HmiTestContext.ProjectId, ProjectRole.Engineer);
        var screenId = await HmiTestData.AddScreenAsync(context, Guid.NewGuid(), "Private");

        await Assert.ThrowsAsync<NotFoundException>(() =>
            context.GetForEdit.HandleAsync(HmiTestData.EditQuery(HmiTestContext.ProjectId, screenId)));

        Assert.Empty(context.Audit.Events);
    }

    [Fact]
    public async Task GetScreenForEdit_returns_draft_without_a_success_audit()
    {
        var context = new HmiTestContext(HmiTestContext.ProjectId, ProjectRole.Engineer);
        var screenId = await HmiTestData.AddScreenAsync(
            context, HmiTestContext.ProjectId, "Draft", withDraft: true, definition: HmiTestData.DefinitionWithElement("draft"));

        var result = await context.GetForEdit.HandleAsync(HmiTestData.EditQuery(HmiTestContext.ProjectId, screenId));

        Assert.Equal("DRAFT", result.Source);
        Assert.Equal(2, result.EditVersion);
        Assert.Equal("draft", Assert.Single(result.Definition.Elements).ElementId);
        Assert.Empty(context.Audit.Events);
    }

    [Fact]
    public async Task GetScreenForEdit_uses_published_version_when_draft_is_missing()
    {
        var context = new HmiTestContext(HmiTestContext.ProjectId, ProjectRole.Administrator);
        var screenId = await HmiTestData.AddScreenAsync(
            context, HmiTestContext.ProjectId, "Published", withDraft: true, published: true,
            definition: HmiTestData.DefinitionWithElement("published"));

        var result = await context.GetForEdit.HandleAsync(HmiTestData.EditQuery(HmiTestContext.ProjectId, screenId));

        Assert.Equal("PUBLISHED", result.Source);
        Assert.Equal("published", Assert.Single(result.Definition.Elements).ElementId);
        Assert.Empty(context.Audit.Events);
    }

    [Fact]
    public async Task GetScreenForEdit_without_any_version_is_not_found()
    {
        var context = new HmiTestContext(HmiTestContext.ProjectId, ProjectRole.Engineer);
        var screenId = await HmiTestData.AddScreenAsync(context, HmiTestContext.ProjectId, "Empty");

        await Assert.ThrowsAsync<NotFoundException>(() =>
            context.GetForEdit.HandleAsync(HmiTestData.EditQuery(HmiTestContext.ProjectId, screenId)));

        Assert.Empty(context.Audit.Events);
    }
}

using ScadaLattice.Application.Exceptions;
using ScadaLattice.Application.HMI;
using ScadaLattice.Application.HMI.Commands;
using ScadaLattice.Application.HMI.Queries;
using ScadaLattice.Domain.Audit;
using ScadaLattice.Domain.HMI;
using ScadaLattice.Domain.HMI.Exceptions;
using ScadaLattice.HmiTests.Support;

namespace ScadaLattice.HmiTests.Application;

public sealed class GetPublishedScreenHandlerTests
{
    [Fact]
    public async Task GetPublishedScreen_non_member_is_not_found_and_audited()
    {
        var context = new HmiTestContext(HmiTestContext.ProjectId);
        var screenId = await HmiTestData.AddScreenAsync(context, HmiTestContext.ProjectId, "Published", true, true);

        await Assert.ThrowsAsync<NotFoundException>(() =>
            context.GetPublished.HandleAsync(HmiTestData.PublishedQuery(HmiTestContext.ProjectId, screenId)));

        HmiAssertions.AssertDenied(context.Audit, NotFoundException.ErrorCode);
    }

    [Fact]
    public async Task GetPublishedScreen_viewer_can_read_without_success_audit()
    {
        var context = new HmiTestContext(HmiTestContext.ProjectId, ProjectRole.Viewer);
        var screenId = await HmiTestData.AddScreenAsync(
            context, HmiTestContext.ProjectId, "Published", true, true, HmiTestData.DefinitionWithElement("visible"));

        var result = await context.GetPublished.HandleAsync(HmiTestData.PublishedQuery(HmiTestContext.ProjectId, screenId));

        Assert.Equal(screenId, result.ScreenId);
        Assert.Equal("visible", Assert.Single(result.Definition.Elements).ElementId);
        Assert.Empty(context.Audit.Events);
    }

    [Fact]
    public async Task GetPublishedScreen_screen_from_another_project_is_not_found()
    {
        var context = new HmiTestContext(HmiTestContext.ProjectId, ProjectRole.Viewer);
        var screenId = await HmiTestData.AddScreenAsync(context, Guid.NewGuid(), "Private", true, true);

        await Assert.ThrowsAsync<NotFoundException>(() =>
            context.GetPublished.HandleAsync(HmiTestData.PublishedQuery(HmiTestContext.ProjectId, screenId)));

        Assert.Empty(context.Audit.Events);
    }

    [Fact]
    public async Task GetPublishedScreen_without_published_version_is_not_found()
    {
        var context = new HmiTestContext(HmiTestContext.ProjectId, ProjectRole.Viewer);
        var screenId = await HmiTestData.AddScreenAsync(context, HmiTestContext.ProjectId, "Draft", withDraft: true);

        await Assert.ThrowsAsync<NotFoundException>(() =>
            context.GetPublished.HandleAsync(HmiTestData.PublishedQuery(HmiTestContext.ProjectId, screenId)));

        Assert.Empty(context.Audit.Events);
    }
}

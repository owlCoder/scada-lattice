using ScadaLattice.Application.Exceptions;
using ScadaLattice.Application.HMI;
using ScadaLattice.Application.HMI.Commands;
using ScadaLattice.Application.HMI.Queries;
using ScadaLattice.Domain.Audit;
using ScadaLattice.Domain.HMI;
using ScadaLattice.Domain.HMI.Exceptions;
using ScadaLattice.HmiTests.Support;

namespace ScadaLattice.HmiTests.Application;

public sealed class ListScreensHandlerTests
{
    [Fact]
    public async Task ListScreens_non_member_is_not_found_and_audited()
    {
        var context = new HmiTestContext(HmiTestContext.ProjectId);

        await Assert.ThrowsAsync<NotFoundException>(() =>
            context.List.HandleAsync(HmiTestData.ListQuery(HmiTestContext.ProjectId)));

        HmiAssertions.AssertDenied(context.Audit, NotFoundException.ErrorCode);
    }

    [Fact]
    public async Task ListScreens_viewer_sees_only_published_screens_without_success_audit()
    {
        var context = new HmiTestContext(HmiTestContext.ProjectId, ProjectRole.Viewer);
        await HmiTestData.AddScreenAsync(context, HmiTestContext.ProjectId, "Draft");
        var publishedId = await HmiTestData.AddScreenAsync(context, HmiTestContext.ProjectId, "Published", true, true);
        await HmiTestData.AddScreenAsync(context, Guid.NewGuid(), "Other project", true, true);

        var result = await context.List.HandleAsync(HmiTestData.ListQuery(HmiTestContext.ProjectId));

        var screen = Assert.Single(result.Screens);
        Assert.Equal(publishedId, screen.ScreenId);
        Assert.False(screen.HasDraft);
        Assert.True(screen.IsPublished);
        Assert.Empty(context.Audit.Events);
    }

    [Fact]
    public async Task ListScreens_engineer_sees_draft_and_published_screens()
    {
        var context = new HmiTestContext(HmiTestContext.ProjectId, ProjectRole.Engineer);
        await HmiTestData.AddScreenAsync(context, HmiTestContext.ProjectId, "Draft", withDraft: true);
        await HmiTestData.AddScreenAsync(context, HmiTestContext.ProjectId, "Published", true, true);

        var result = await context.List.HandleAsync(HmiTestData.ListQuery(HmiTestContext.ProjectId));

        Assert.Equal(2, result.Screens.Count);
        Assert.Contains(result.Screens, screen => screen.HasDraft && !screen.IsPublished);
        Assert.Contains(result.Screens, screen => !screen.HasDraft && screen.IsPublished);
        Assert.Empty(context.Audit.Events);
    }
}

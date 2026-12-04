using ScadaLattice.Application.Abstractions;
using ScadaLattice.Application.Exceptions;
using ScadaLattice.Application.Projects;
using ScadaLattice.Infrastructure.Development;
using ScadaLattice.Infrastructure.ProjectRepository.InMemory;
using ScadaLattice.ProjectTests.Support;

namespace ScadaLattice.ProjectTests.Application;

public sealed class ListProjectsTests
{
    [Fact]
    public async Task List_returns_only_visible_projects_in_repository_order()
    {
        var context = new TestContext();
        var first = ProjectExamples.Create(name: "Prvi projekat");
        var hidden = ProjectExamples.Create(name: "Privatan projekat", createdAt: first.CreatedAt.AddMinutes(1));
        var last = ProjectExamples.Create(name: "Poslednji projekat", createdAt: first.CreatedAt.AddMinutes(2));
        await context.Repository.SaveAsync(last, 0);
        await context.Repository.SaveAsync(hidden, 0);
        await context.Repository.SaveAsync(first, 0);
        context.Authorization.Visible.UnionWith(new[] { first.Id, last.Id });

        var result = await context.Handler.HandleAsync();

        Assert.Equal(new[] { first.Id, last.Id }, result.Projects.Select(project => project.ProjectId));
        Assert.Equal(first.Name, result.Projects[0].Name);
        Assert.Equal(first.ConfigVersion, result.Projects[0].ConfigVersion);
        Assert.Equal(first.Status, result.Projects[0].Status);
        Assert.Equal(first.CreatedAt, result.Projects[0].CreatedAt);
        Assert.Equal(first.UpdatedAt, result.Projects[0].UpdatedAt);
        Assert.Equal(3, context.Authorization.Checked.Count);
        Assert.DoesNotContain(result.Projects, project => project.ProjectId == hidden.Id);
        Assert.Equal(3, (await context.Repository.ListAsync()).Count);
        var audit = Assert.Single(context.Audit.Events);
        Assert.Equal("project.list", audit.Action);
        Assert.Equal("SUCCEEDED", audit.Outcome);
        Assert.Equal("reader-1", audit.ActorId);
        Assert.Equal("list-request-1", audit.CorrelationId);
        Assert.Null(audit.ResourceId);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task No_visible_projects_returns_an_empty_list(bool hasHiddenProject)
    {
        var context = new TestContext();
        if (hasHiddenProject)
        {
            await context.Repository.SaveAsync(ProjectExamples.Create(), 0);
        }

        var result = await context.Handler.HandleAsync();

        Assert.Empty(result.Projects);
        Assert.Equal("SUCCEEDED", Assert.Single(context.Audit.Events).Outcome);
    }

    [Fact]
    public async Task Anonymous_caller_is_rejected_and_audited_without_checking_project_permissions()
    {
        var context = new TestContext(userId: null);

        await Assert.ThrowsAsync<UnauthenticatedException>(() => context.Handler.HandleAsync());

        Assert.Empty(context.Authorization.Checked);
        var audit = Assert.Single(context.Audit.Events);
        Assert.Equal("DENIED", audit.Outcome);
        Assert.Equal("UNAUTHENTICATED", audit.Reason);
        Assert.Null(audit.ActorId);
    }

    [Fact]
    public async Task Authorization_failure_does_not_return_a_partial_successful_list()
    {
        var context = new TestContext();
        await context.Repository.SaveAsync(ProjectExamples.Create(), 0);
        var failure = new InvalidOperationException("Authorization unavailable.");
        context.Authorization.Failure = failure;

        var actual = await Assert.ThrowsAsync<InvalidOperationException>(() => context.Handler.HandleAsync());

        Assert.Same(failure, actual);
        Assert.Empty(context.Audit.Events);
    }

    private sealed class TestContext
    {
        public InMemoryProjectRepository Repository { get; } = new(new InMemoryProjectStore());
        public AuthorizationStub Authorization { get; } = new();
        public DevelopmentProjectAuditPort Audit { get; } = new();
        public ListProjectsHandler Handler { get; }

        public TestContext(string? userId = "reader-1")
        {
            Handler = new ListProjectsHandler(
                Repository, new UserStub(userId), Authorization, Audit, new CorrelationStub(), TimeProvider.System);
        }
    }

    private sealed record UserStub(string? UserId) : ICurrentUser;

    private sealed class CorrelationStub : ICorrelationContext
    {
        public string CorrelationId => "list-request-1";
    }

    private sealed class AuthorizationStub : IProjectAuthorizationPort
    {
        public HashSet<Guid> Visible { get; } = new();
        public List<Guid> Checked { get; } = new();
        public Exception? Failure { get; set; }

        public Task<bool> IsAllowedAsync(string userId, ProjectAction action, Guid? projectId,
            CancellationToken cancellationToken = default)
        {
            Assert.Equal("reader-1", userId);
            Assert.Equal(ProjectAction.Read, action);
            Assert.NotNull(projectId);
            Checked.Add(projectId.Value);
            return Failure is null
                ? Task.FromResult(Visible.Contains(projectId.Value))
                : Task.FromException<bool>(Failure);
        }
    }
}

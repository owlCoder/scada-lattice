using Microsoft.AspNetCore.Mvc;
using ScadaLattice.Adapters.Rest.Projects;
using ScadaLattice.Application.Abstractions;
using ScadaLattice.Application.Exceptions;
using ScadaLattice.Application.Projects;
using ScadaLattice.Domain.Project;
using ScadaLattice.Infrastructure.Development;
using ScadaLattice.Infrastructure.ProjectIdempotency.InMemory;
using ScadaLattice.Infrastructure.ProjectRepository.InMemory;
using ScadaLattice.ProjectTests.Support;

namespace ScadaLattice.ProjectTests.Application;

public sealed class GetProjectTests
{
    [Fact]
    public async Task Visible_project_returns_details_and_history_through_the_controller_without_modification()
    {
        var context = new TestContext();
        var project = ProjectExamples.Create();
        await context.Repository.SaveAsync(project, 0);
        project.RecordConfigurationChange(1, "editor-2", ProjectExamples.CreatedAt.AddMinutes(1));
        await context.Repository.SaveAsync(project, 1);

        var action = await context.Controller.GetAsync(project.Id, context.Handler, CancellationToken.None);

        var ok = Assert.IsType<OkObjectResult>(action.Result);
        Assert.Equal(200, ok.StatusCode);
        var response = Assert.IsType<GetProjectResponse>(ok.Value);
        Assert.Equal(project.Id, response.ProjectId);
        Assert.Equal(project.Name, response.Name);
        Assert.Equal(project.Ownership.UserId, response.OwnerId);
        Assert.Equal(2, response.ConfigVersion);
        Assert.Equal("Active", response.Status);
        Assert.Equal(project.CreatedAt, response.CreatedAt);
        Assert.Equal(project.UpdatedAt, response.UpdatedAt);
        Assert.Equal(new[] { "CREATED", "CONFIG_CHANGED" }, response.Versions.Select(v => v.Reason));
        Assert.Equal("editor-2", response.Versions[1].ChangedBy);
        Assert.Equal(project.UpdatedAt, response.Versions[1].OccurredAt);
        var stored = await context.Repository.GetAsync(project.Id);
        Assert.NotNull(stored);
        Assert.Equal(2, stored.ConfigVersion);
        Assert.Equal(2, stored.Versions.Count);
        Assert.Equal(project.Id, context.Authorization.RequestedProject);
        var audit = Assert.Single(context.Audit.Events);
        Assert.Equal("project.get", audit.Action);
        Assert.Equal("SUCCEEDED", audit.Outcome);
        Assert.Equal("reader-1", audit.ActorId);
        Assert.Equal("get-request-1", audit.CorrelationId);
        Assert.Equal(TimeSpan.Zero, audit.OccurredAt.Offset);
    }

    [Fact]
    public async Task Invisible_project_returns_not_found_without_reading_its_data()
    {
        var context = new TestContext(allowed: false);
        var privateProject = ProjectExamples.Create(name: "Privatan projekat");
        await context.Repository.SaveAsync(privateProject, 0);
        context.Repository.FailOnRead = true;

        await Assert.ThrowsAsync<ProjectNotFoundException>(() =>
            context.Handler.HandleAsync(new GetProjectQuery(privateProject.Id)));

        Assert.Equal(0, context.Repository.Reads);
        var audit = Assert.Single(context.Audit.Events);
        Assert.Equal("DENIED", audit.Outcome);
        Assert.Equal("FORBIDDEN", audit.Reason);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Missing_or_empty_project_identifier_returns_not_found(bool emptyIdentifier)
    {
        var context = new TestContext();
        var id = emptyIdentifier ? Guid.Empty : Guid.NewGuid();

        await Assert.ThrowsAsync<ProjectNotFoundException>(() => context.Handler.HandleAsync(new GetProjectQuery(id)));

        Assert.Equal(emptyIdentifier ? 0 : 1, context.Repository.Reads);
        Assert.Equal("PROJECT_NOT_FOUND", Assert.Single(context.Audit.Events).Reason);
    }

    [Fact]
    public async Task Anonymous_request_does_not_check_permissions_or_read_the_repository()
    {
        var context = new TestContext(userId: null);

        await Assert.ThrowsAsync<UnauthenticatedException>(() =>
            context.Handler.HandleAsync(new GetProjectQuery(Guid.NewGuid())));

        Assert.Equal(0, context.Repository.Reads);
        Assert.Null(context.Authorization.RequestedProject);
        Assert.Equal("UNAUTHENTICATED", Assert.Single(context.Audit.Events).Reason);
    }

    [Fact]
    public async Task Authorization_service_failure_is_not_disguised_as_a_missing_project()
    {
        var context = new TestContext();
        var failure = new InvalidOperationException("Authorization unavailable.");
        context.Authorization.Failure = failure;

        var actual = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            context.Handler.HandleAsync(new GetProjectQuery(Guid.NewGuid())));

        Assert.Same(failure, actual);
        Assert.Equal(0, context.Repository.Reads);
        Assert.Empty(context.Audit.Events);
    }

    private sealed class TestContext
    {
        public ReadTrackingRepository Repository { get; }
        public AuthorizationStub Authorization { get; }
        public DevelopmentProjectAuditPort Audit { get; } = new();
        public GetProjectHandler Handler { get; }
        public ProjectsController Controller { get; }

        public TestContext(string? userId = "reader-1", bool allowed = true)
        {
            var store = new InMemoryProjectStore();
            Repository = new ReadTrackingRepository(new InMemoryProjectRepository(store));
            Authorization = new AuthorizationStub(allowed);
            var user = new UserStub(userId);
            var correlation = new CorrelationStub();
            Handler = new GetProjectHandler(Repository, user, Authorization, Audit, correlation, TimeProvider.System);
            Controller = new ProjectsController(new CreateProjectHandler(
                Repository, user, Authorization, Audit, correlation, TimeProvider.System,
                new InMemoryProjectIdempotencyPort(new InMemoryUnitOfWork(store)), new AcceptingMembershipRepository()));
        }
    }

    private sealed record UserStub(string? UserId) : ICurrentUser;

    private sealed class CorrelationStub : ICorrelationContext
    {
        public string CorrelationId => "get-request-1";
    }

    private sealed class AuthorizationStub(bool allowed) : IProjectAuthorizationPort
    {
        public Guid? RequestedProject { get; private set; }
        public Exception? Failure { get; set; }

        public Task<bool> IsAllowedAsync(string userId, ProjectAction action, Guid? projectId,
            CancellationToken cancellationToken = default)
        {
            Assert.Equal(ProjectAction.Read, action);
            RequestedProject = projectId;
            return Failure is null ? Task.FromResult(allowed) : Task.FromException<bool>(Failure);
        }
    }

    private sealed class ReadTrackingRepository(IProjectRepository inner) : IProjectRepository
    {
        public int Reads { get; private set; }
        public bool FailOnRead { get; set; }

        public Task<ScadaProject?> GetAsync(Guid id, CancellationToken cancellationToken = default)
        {
            Reads++;
            if (FailOnRead) throw new InvalidOperationException("Private project data must not be read.");
            return inner.GetAsync(id, cancellationToken);
        }

        public Task SaveAsync(ScadaProject project, int expectedConfigVersion, CancellationToken cancellationToken = default) =>
            inner.SaveAsync(project, expectedConfigVersion, cancellationToken);
        public Task<IReadOnlyList<ScadaProject>> ListAsync(CancellationToken cancellationToken = default) =>
            inner.ListAsync(cancellationToken);
        public Task<bool> ExistsByNameAsync(string ownerId, string name, CancellationToken cancellationToken = default) =>
            inner.ExistsByNameAsync(ownerId, name, cancellationToken);
    }
}

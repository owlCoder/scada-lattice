using ScadaLattice.Application.Abstractions;
using ScadaLattice.Application.Exceptions;
using ScadaLattice.Application.Projects;
using ScadaLattice.Domain.Project;
using ScadaLattice.Infrastructure.Development;
using ScadaLattice.Infrastructure.ProjectIdempotency.InMemory;
using ScadaLattice.Infrastructure.ProjectRepository.InMemory;
using ScadaLattice.ProjectTests.Support;
using ScadaLattice.Domain.AccessControl;

namespace ScadaLattice.ProjectTests.Application;

public sealed class CopyProjectTests
{
    [Fact]
    public async Task Copy_has_new_identity_version_one_and_can_change_without_changing_the_source()
    {
        var context = new TestContext();
        var source = await context.SeedAsync();
        source.RecordConfigurationChange(1, "editor", ProjectExamples.CreatedAt.AddMinutes(1));
        await context.Repository.SaveAsync(source, 1);

        var result = await context.Handler.HandleAsync(context.Command(source.Id));

        Assert.NotEqual(source.Id, result.ProjectId);
        Assert.Equal(1, result.ConfigVersion);
        var copy = await context.Repository.GetAsync(result.ProjectId);
        Assert.NotNull(copy);
        Assert.Equal("Kopija projekta", copy.Name);
        Assert.Equal("copy-user", copy.Ownership.UserId);
        // The author administers the copy only; the source project memberships stay as they were.
        Assert.Equal(RoleType.Administrator, Assert.Single(context.Memberships.Roles,
            entry => entry.Key == ("copy-user", copy.Id)).Value);
        Assert.DoesNotContain(context.Memberships.Roles, entry => entry.Key.ProjectId == source.Id);
        Assert.Equal(ProjectConfigChangeReason.Copied, Assert.Single(copy.Versions).Reason);
        Assert.Equal((source.Id, copy.Id), Assert.Single(context.Transfer.Calls));
        copy.RecordConfigurationChange(1, "copy-user", copy.UpdatedAt.AddMinutes(1));
        await context.Repository.SaveAsync(copy, 1);
        var original = await context.Repository.GetAsync(source.Id);
        Assert.NotNull(original);
        Assert.Equal(source.UpdatedAt, original.UpdatedAt);
        Assert.Equal("Postrojenje A", original.Name);
        Assert.Equal(2, original.ConfigVersion);
        var audit = Assert.Single(context.Audit.Events);
        Assert.Equal("project.copy", audit.Action);
        Assert.Equal("SUCCEEDED", audit.Outcome);
        Assert.Equal(result.ProjectId, audit.ResourceId);
        Assert.Equal("copy-request-1", audit.CorrelationId);
    }

    [Fact]
    public async Task Replay_reuses_the_copy_and_changed_content_conflicts()
    {
        var context = new TestContext();
        var source = await context.SeedAsync();
        var command = context.Command(source.Id);

        var first = await context.Handler.HandleAsync(command);
        var replay = await context.Handler.HandleAsync(command with { Name = "  Kopija projekta  " });
        await Assert.ThrowsAsync<IdempotencyConflictException>(() =>
            context.Handler.HandleAsync(command with { Name = "Druga kopija" }));

        Assert.Equal(first, replay);
        Assert.Single(context.Transfer.Calls);
        Assert.Equal(2, (await context.Repository.ListAsync()).Count);
    }

    [Fact]
    public async Task The_source_identifier_is_part_of_the_request_fingerprint()
    {
        var context = new TestContext();
        var first = await context.SeedAsync();
        var second = ProjectExamples.Create(name: "Drugi izvor");
        await context.Repository.SaveAsync(second, 0);
        await context.Handler.HandleAsync(context.Command(first.Id));

        await Assert.ThrowsAsync<IdempotencyConflictException>(() =>
            context.Handler.HandleAsync(context.Command(second.Id)));

        Assert.Single(context.Transfer.Calls);
        Assert.Equal(3, (await context.Repository.ListAsync()).Count);
    }

    [Fact]
    public async Task Transfer_failure_rolls_back_the_copy_and_allows_retrying_the_same_key()
    {
        var context = new TestContext();
        var source = await context.SeedAsync();
        var failure = new DependencyUnavailableException();
        context.Transfer.Failure = failure;

        var actual = await Assert.ThrowsAsync<DependencyUnavailableException>(() =>
            context.Handler.HandleAsync(context.Command(source.Id)));

        Assert.Same(failure, actual);
        Assert.Equal(source.Id, Assert.Single(await context.Repository.ListAsync()).Id);
        context.Transfer.Failure = null;
        var retry = await context.Handler.HandleAsync(context.Command(source.Id));
        Assert.NotEqual(source.Id, retry.ProjectId);
        Assert.Equal(2, (await context.Repository.ListAsync()).Count);
    }

    [Theory]
    [InlineData(ProjectAction.Read)]
    [InlineData(ProjectAction.Copy)]
    [InlineData(ProjectAction.Create)]
    public async Task Denied_permission_prevents_copying(ProjectAction denied)
    {
        var context = new TestContext();
        var source = await context.SeedAsync();
        context.Authorization.Denied = denied;

        var exception = await Record.ExceptionAsync(() => context.Handler.HandleAsync(context.Command(source.Id)));

        if (denied == ProjectAction.Read) Assert.IsType<ProjectNotFoundException>(exception);
        else Assert.IsType<ForbiddenException>(exception);
        Assert.Empty(context.Transfer.Calls);
        Assert.Single(await context.Repository.ListAsync());
        Assert.Equal("DENIED", Assert.Single(context.Audit.Events).Outcome);
    }

    [Fact]
    public async Task Missing_source_does_not_create_a_destination()
    {
        var context = new TestContext();

        await Assert.ThrowsAsync<ProjectNotFoundException>(() =>
            context.Handler.HandleAsync(context.Command(Guid.NewGuid())));

        Assert.Empty(await context.Repository.ListAsync());
        Assert.Empty(context.Transfer.Calls);
    }

    private sealed class TestContext
    {
        public InMemoryProjectRepository Repository { get; }
        public AuthorizationStub Authorization { get; } = new();
        public TransferStub Transfer { get; } = new();
        public DevelopmentProjectAuditPort Audit { get; } = new();
        public AcceptingMembershipRepository Memberships { get; } = new();
        public CopyProjectHandler Handler { get; }

        public TestContext()
        {
            var store = new InMemoryProjectStore();
            Repository = new InMemoryProjectRepository(store);
            Handler = new CopyProjectHandler(Repository, new UserStub(), Authorization, Audit,
                new CorrelationStub(), TimeProvider.System,
                new InMemoryProjectIdempotencyPort(new InMemoryUnitOfWork(store)), Memberships, Transfer);
        }

        public async Task<ScadaProject> SeedAsync()
        {
            var project = ProjectExamples.Create();
            await Repository.SaveAsync(project, 0);
            return project;
        }

        public CopyProjectCommand Command(Guid sourceId) => new(sourceId, "Kopija projekta", "copy-key-1");
    }

    private sealed class UserStub : ICurrentUser
    {
        public string UserId => "copy-user";
    }

    private sealed class CorrelationStub : ICorrelationContext
    {
        public string CorrelationId => "copy-request-1";
    }

    private sealed class AuthorizationStub : IProjectAuthorizationPort
    {
        public ProjectAction? Denied { get; set; }
        public Task<bool> IsAllowedAsync(string userId, ProjectAction action, Guid? projectId,
            CancellationToken cancellationToken = default) => Task.FromResult(action != Denied);
    }

    private sealed class TransferStub : IProjectConfigurationCopyPort
    {
        public List<(Guid Source, Guid Destination)> Calls { get; } = new();
        public Exception? Failure { get; set; }
        public Task CopyAsync(Guid sourceProjectId, Guid destinationProjectId,
            CancellationToken cancellationToken = default)
        {
            Calls.Add((sourceProjectId, destinationProjectId));
            return Failure is null ? Task.CompletedTask : Task.FromException(Failure);
        }
    }
}

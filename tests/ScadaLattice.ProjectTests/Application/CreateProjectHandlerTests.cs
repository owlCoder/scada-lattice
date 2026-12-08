using ScadaLattice.Application.Abstractions;
using ScadaLattice.Application.Exceptions;
using ScadaLattice.Application.Projects;
using ScadaLattice.Domain.Project;
using ScadaLattice.Infrastructure.ProjectIdempotency.InMemory;
using ScadaLattice.Infrastructure.ProjectRepository.InMemory;
using ScadaLattice.ProjectTests.Support;
using ScadaLattice.Domain.AccessControl;

namespace ScadaLattice.ProjectTests.Application;

public sealed class CreateProjectHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 8, 12, 0, 0, TimeSpan.Zero);
    private const string ActorId = "engineer-1";
    private const string CorrelationId = "request-create-1";
    private const string Key = "create-request-1";

    [Fact]
    public async Task Create_saves_the_project_and_reports_its_identity_version_and_audit()
    {
        var context = new TestContext();

        var result = await context.Handler.HandleAsync(new CreateProjectCommand("  Postrojenje A  ", Key));

        var project = Assert.Single(await context.Repository.ListAsync());
        Assert.NotEqual(Guid.Empty, result.ProjectId);
        Assert.Equal(project.Id, result.ProjectId);
        Assert.Equal(1, result.ConfigVersion);
        Assert.Equal(1, project.ConfigVersion);
        Assert.Equal("Postrojenje A", project.Name);
        Assert.Equal(RoleType.Administrator, context.Memberships.Roles[(ActorId, project.Id)]);
        Assert.Equal(ActorId, project.Ownership.UserId);
        Assert.Equal(Now, project.CreatedAt);
        Assert.Equal(Now, project.UpdatedAt);

        var version = Assert.Single(project.Versions);
        Assert.Equal(ProjectConfigChangeReason.Created, version.Reason);
        Assert.Equal(ActorId, version.ChangedBy);

        var authorization = Assert.Single(context.Authorization.Calls);
        Assert.Equal(ActorId, authorization.UserId);
        Assert.Equal(ProjectAction.Create, authorization.Action);
        Assert.Null(authorization.ProjectId);

        var audit = AssertAudit(context, ActorId, "SUCCEEDED", reason: null);
        Assert.Equal(project.Id, audit.ResourceId);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Missing_identity_is_rejected_without_creating_a_project(string? userId)
    {
        var context = new TestContext(userId: userId);

        var exception = await Assert.ThrowsAsync<UnauthenticatedException>(() =>
            context.Handler.HandleAsync(new CreateProjectCommand("Postrojenje A", Key)));

        Assert.Equal("UNAUTHENTICATED", exception.Code);
        Assert.Empty(context.Authorization.Calls);
        Assert.Empty(await context.Repository.ListAsync());
        var audit = AssertAudit(context, actorId: null, outcome: "DENIED", reason: "UNAUTHENTICATED");
        Assert.Null(audit.ResourceId);
    }

    [Fact]
    public async Task Denied_permission_is_audited_without_changing_existing_projects()
    {
        var context = new TestContext(allowed: false);
        var existing = ScadaProject.Create(
            Guid.NewGuid(), "Postojeci projekat", ActorId, ActorId, Now, ProjectConfigChangeReason.Created);
        await context.Repository.SaveAsync(existing, ProjectConfigVersions.NotStored);

        var exception = await Assert.ThrowsAsync<ForbiddenException>(() =>
            context.Handler.HandleAsync(new CreateProjectCommand("Novi projekat", Key)));

        Assert.Equal("FORBIDDEN", exception.Code);
        Assert.Single(context.Authorization.Calls);
        var stored = Assert.Single(await context.Repository.ListAsync());
        Assert.Equal(existing.Id, stored.Id);
        Assert.Equal(1, stored.ConfigVersion);
        Assert.Single(stored.Versions);
        var audit = AssertAudit(context, ActorId, "DENIED", "FORBIDDEN");
        Assert.Null(audit.ResourceId);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Missing_name_preserves_the_domain_error_and_is_audited(string? name)
    {
        var context = new TestContext();

        var exception = await Assert.ThrowsAsync<InvalidProjectNameException>(() =>
            context.Handler.HandleAsync(new CreateProjectCommand(name, Key)));

        Assert.Equal(ProjectNameViolation.Missing, exception.Violation);
        Assert.Empty(await context.Repository.ListAsync());
        var audit = AssertAudit(context, ActorId, "FAILED", "PROJECT_NAME_INVALID");
        Assert.Null(audit.ResourceId);
    }

    [Fact]
    public async Task Duplicate_name_is_rejected_without_modifying_the_original()
    {
        var context = new TestContext();
        var first = await context.Handler.HandleAsync(new CreateProjectCommand("Postrojenje A", Key));
        context.Audit.Events.Clear();

        var exception = await Assert.ThrowsAsync<DuplicateProjectNameException>(() =>
            context.Handler.HandleAsync(new CreateProjectCommand("  Postrojenje A  ", "another-request")));

        Assert.Equal("DUPLICATE_PROJECT_NAME", exception.Code);
        var stored = Assert.Single(await context.Repository.ListAsync());
        Assert.Equal(first.ProjectId, stored.Id);
        Assert.Equal(1, stored.ConfigVersion);
        Assert.Single(stored.Versions);
        var audit = AssertAudit(context, ActorId, "FAILED", "DUPLICATE_PROJECT_NAME");
        Assert.Null(audit.ResourceId);
    }

    [Fact]
    public async Task Authorization_failure_is_propagated_without_creating_a_project()
    {
        var context = new TestContext();
        var failure = new InvalidOperationException("Authorization service unavailable.");
        context.Authorization.Failure = failure;

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            context.Handler.HandleAsync(new CreateProjectCommand("Postrojenje A", Key)));

        Assert.Same(failure, exception);
        Assert.Empty(await context.Repository.ListAsync());
        Assert.Empty(context.Audit.Events);
    }

    [Fact]
    public async Task Already_cancelled_request_does_not_create_a_project_or_call_external_ports()
    {
        var context = new TestContext();
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            context.Handler.HandleAsync(new CreateProjectCommand("Postrojenje A", Key), cancellation.Token));

        Assert.Empty(await context.Repository.ListAsync());
        Assert.Empty(context.Authorization.Calls);
        Assert.Empty(context.Audit.Events);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("bad,key")]
    public async Task Invalid_key_is_audited_without_creating_a_project(string? key)
    {
        var context = new TestContext();

        await Assert.ThrowsAsync<InvalidIdempotencyKeyException>(() =>
            context.Handler.HandleAsync(new CreateProjectCommand("Postrojenje A", key)));

        Assert.Empty(await context.Repository.ListAsync());
        var audit = AssertAudit(context, ActorId, "FAILED", "IDEMPOTENCY_KEY_INVALID");
        Assert.Null(audit.ResourceId);
    }

    [Fact]
    public async Task Repeating_a_request_with_the_same_normalized_name_reuses_the_project()
    {
        var context = new TestContext();

        var first = await context.Handler.HandleAsync(new CreateProjectCommand("Postrojenje A", Key));
        var repeated = await context.Handler.HandleAsync(new CreateProjectCommand("  Postrojenje A  ", Key));

        Assert.Equal(first, repeated);
        Assert.Equal(first.ProjectId, Assert.Single(await context.Repository.ListAsync()).Id);
        Assert.Equal(2, context.Authorization.Calls.Count);
        Assert.Equal(2, context.Audit.Events.Count);
        Assert.All(context.Audit.Events, audit =>
        {
            Assert.Equal("SUCCEEDED", audit.Outcome);
            Assert.Equal(first.ProjectId, audit.ResourceId);
        });
        Assert.NotEqual(context.Audit.Events[0].EventId, context.Audit.Events[1].EventId);
    }

    [Fact]
    public async Task Reusing_a_key_with_a_changed_name_is_audited_as_a_conflict()
    {
        var context = new TestContext();
        var first = await context.Handler.HandleAsync(new CreateProjectCommand("Postrojenje A", Key));
        context.Audit.Events.Clear();

        await Assert.ThrowsAsync<IdempotencyConflictException>(() =>
            context.Handler.HandleAsync(new CreateProjectCommand("Postrojenje B", Key)));

        var stored = Assert.Single(await context.Repository.ListAsync());
        Assert.Equal(first.ProjectId, stored.Id);
        Assert.Equal("Postrojenje A", stored.Name);
        AssertAudit(context, ActorId, "FAILED", "IDEMPOTENCY_CONFLICT");
    }

    [Fact]
    public async Task Revoked_permission_is_checked_before_replaying_a_saved_result()
    {
        var context = new TestContext();
        var command = new CreateProjectCommand("Postrojenje A", Key);
        var first = await context.Handler.HandleAsync(command);
        context.Authorization.Allowed = false;
        context.Audit.Events.Clear();

        await Assert.ThrowsAsync<ForbiddenException>(() => context.Handler.HandleAsync(command));

        Assert.Equal(2, context.Authorization.Calls.Count);
        Assert.Equal(first.ProjectId, Assert.Single(await context.Repository.ListAsync()).Id);
        AssertAudit(context, ActorId, "DENIED", "FORBIDDEN");
    }

    [Fact]
    public async Task Retrying_after_an_audit_delivery_failure_does_not_create_another_project()
    {
        var context = new TestContext();
        var failure = new InvalidOperationException("Audit service unavailable.");
        context.Audit.Failure = failure;
        var command = new CreateProjectCommand("Postrojenje A", Key);

        var actual = await Assert.ThrowsAsync<InvalidOperationException>(() => context.Handler.HandleAsync(command));
        Assert.Same(failure, actual);
        var saved = Assert.Single(await context.Repository.ListAsync());
        Assert.Empty(context.Audit.Events);

        context.Audit.Failure = null;
        var retry = await context.Handler.HandleAsync(command);

        Assert.Equal(saved.Id, retry.ProjectId);
        Assert.Single(await context.Repository.ListAsync());
        AssertAudit(context, ActorId, "SUCCEEDED", reason: null);
    }

    private static ProjectAuditEvent AssertAudit(
        TestContext context,
        string? actorId,
        string outcome,
        string? reason)
    {
        var audit = Assert.Single(context.Audit.Events);
        Assert.NotEqual(Guid.Empty, audit.EventId);
        Assert.Equal(Now, audit.OccurredAt);
        Assert.Equal(TimeSpan.Zero, audit.OccurredAt.Offset);
        Assert.Equal(actorId, audit.ActorId);
        Assert.Equal("project.create", audit.Action);
        Assert.Equal(outcome, audit.Outcome);
        Assert.Equal(reason, audit.Reason);
        Assert.Equal(CorrelationId, audit.CorrelationId);
        return audit;
    }

    private sealed class TestContext
    {
        public InMemoryProjectRepository Repository { get; }
        public AuthorizationStub Authorization { get; }
        public AuditStub Audit { get; } = new();
        public AcceptingMembershipRepository Memberships { get; } = new();
        public CreateProjectHandler Handler { get; }

        public TestContext(string? userId = ActorId, bool allowed = true)
        {
            var store = new InMemoryProjectStore();
            Repository = new InMemoryProjectRepository(store);
            Authorization = new AuthorizationStub(allowed);
            Handler = new CreateProjectHandler(
                Repository, new CurrentUserStub(userId), Authorization, Audit,
                new CorrelationStub(), new FixedTimeProvider(),
                new InMemoryProjectIdempotencyPort(new InMemoryUnitOfWork(store)), Memberships);
        }
    }

    private sealed record CurrentUserStub(string? UserId) : ICurrentUser;

    private sealed class CorrelationStub : ICorrelationContext
    {
        public string CorrelationId => CreateProjectHandlerTests.CorrelationId;
    }

    private sealed class FixedTimeProvider : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class AuthorizationStub(bool allowed) : IProjectAuthorizationPort
    {
        public List<(string UserId, ProjectAction Action, Guid? ProjectId)> Calls { get; } = new();
        public Exception? Failure { get; set; }
        public bool Allowed { get; set; } = allowed;

        public Task<bool> IsAllowedAsync(
            string userId, ProjectAction action, Guid? projectId, CancellationToken cancellationToken = default)
        {
            Calls.Add((userId, action, projectId));
            return Failure is null ? Task.FromResult(Allowed) : Task.FromException<bool>(Failure);
        }
    }

    private sealed class AuditStub : IProjectAuditPort
    {
        public List<ProjectAuditEvent> Events { get; } = new();
        public Exception? Failure { get; set; }

        public Task WriteAsync(ProjectAuditEvent auditEvent, CancellationToken cancellationToken = default)
        {
            if (Failure is not null)
            {
                return Task.FromException(Failure);
            }

            Events.Add(auditEvent);
            return Task.CompletedTask;
        }
    }
}

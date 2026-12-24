using ScadaLattice.Application.Abstractions;
using ScadaLattice.Application.Audit;
using ScadaLattice.Application.Exceptions;
using ScadaLattice.Application.Projects;
using ScadaLattice.AuditTests.Support;
using ScadaLattice.Domain.Audit;
using ScadaLattice.Domain.Project;
using ScadaLattice.Infrastructure.AuditRepository.InMemory;

namespace ScadaLattice.AuditTests.Application;

public sealed class SearchAuditEventsHandlerTests
{
    private static readonly Guid ProjectId = AuditExamples.IdEndingIn(100);
    private static readonly Guid OtherProjectId = AuditExamples.IdEndingIn(200);

    [Fact]
    public async Task Visible_project_returns_only_its_own_events_newest_first()
    {
        var context = new TestContext();
        var older = AuditExamples.Create(projectId: ProjectId);
        var newer = AuditExamples.Create(projectId: ProjectId, occurredAt: AuditExamples.OccurredAt.AddMinutes(1));
        await context.Repository.AppendAsync(older);
        await context.Repository.AppendAsync(newer);
        await context.Repository.AppendAsync(AuditExamples.Create(projectId: OtherProjectId));
        await context.Repository.AppendAsync(AuditExamples.Create(projectId: null));

        var page = await context.Handler.HandleAsync(new AuditEventQuery(ProjectId));

        Assert.Equal(new[] { newer.Id, older.Id }, page.Items.Select(item => item.Id));
        Assert.Equal(2, page.TotalCount);
        Assert.Equal(("reader-1", ProjectAction.Read, ProjectId), Assert.Single(context.Authorization.Calls));
    }

    [Fact]
    public async Task Query_reaches_the_repository_unchanged()
    {
        var context = new TestContext();
        var query = new AuditEventQuery(
            ProjectId, AuditCategory.Security, "operator-1", AuditExamples.IdEndingIn(1),
            AuditExamples.OccurredAt, AuditExamples.OccurredAt.AddHours(1), "req-0001", Page: 3, PageSize: 20);

        await context.Handler.HandleAsync(query);

        Assert.Equal(query, Assert.Single(context.Repository.Queries));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Anonymous_request_is_rejected_before_anything_else(string? userId)
    {
        var context = new TestContext(userId);

        // The query is invalid too: an anonymous caller must still get only the authentication error.
        await Assert.ThrowsAsync<UnauthenticatedException>(() =>
            context.Handler.HandleAsync(new AuditEventQuery()));

        Assert.Empty(context.Authorization.Calls);
        Assert.Empty(context.Repository.Queries);
    }

    [Fact]
    public async Task Missing_project_filter_is_rejected_without_searching()
    {
        var context = new TestContext();

        var error = await Assert.ThrowsAsync<InvalidAuditQueryException>(() =>
            context.Handler.HandleAsync(new AuditEventQuery(ActorId: "operator-1")));

        Assert.Equal("AUDIT_QUERY_INVALID", error.Code);
        Assert.Empty(context.Authorization.Calls);
        Assert.Empty(context.Repository.Queries);
    }

    [Fact]
    public async Task Invalid_query_is_rejected_before_checking_access()
    {
        var context = new TestContext(allowed: false);

        await Assert.ThrowsAsync<InvalidAuditQueryException>(() =>
            context.Handler.HandleAsync(new AuditEventQuery(ProjectId, Page: 0)));
        await Assert.ThrowsAsync<InvalidAuditQueryException>(() =>
            context.Handler.HandleAsync(new AuditEventQuery(Guid.Empty)));

        Assert.Empty(context.Authorization.Calls);
        Assert.Empty(context.Repository.Queries);
    }

    [Fact]
    public async Task Invisible_project_looks_missing_and_its_events_are_not_read()
    {
        var context = new TestContext(allowed: false);
        await context.Repository.AppendAsync(AuditExamples.Create(projectId: ProjectId));

        await Assert.ThrowsAsync<ProjectNotFoundException>(() =>
            context.Handler.HandleAsync(new AuditEventQuery(ProjectId)));

        Assert.Empty(context.Repository.Queries);
    }

    [Fact]
    public async Task Authorization_failure_is_not_disguised_as_a_missing_project()
    {
        var context = new TestContext();
        var failure = new InvalidOperationException("Authorization unavailable.");
        context.Authorization.Failure = failure;

        var actual = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            context.Handler.HandleAsync(new AuditEventQuery(ProjectId)));

        Assert.Same(failure, actual);
        Assert.Empty(context.Repository.Queries);
    }

    private sealed class TestContext
    {
        public RecordingRepository Repository { get; } = new();
        public AuthorizationStub Authorization { get; }
        public SearchAuditEventsHandler Handler { get; }

        public TestContext(string? userId = "reader-1", bool allowed = true)
        {
            Authorization = new AuthorizationStub(allowed);
            Handler = new SearchAuditEventsHandler(Repository, new UserStub(userId), Authorization);
        }
    }

    private sealed record UserStub(string? UserId) : ICurrentUser;

    private sealed class AuthorizationStub(bool allowed) : IProjectAuthorizationPort
    {
        public List<(string UserId, ProjectAction Action, Guid? ProjectId)> Calls { get; } = new();
        public Exception? Failure { get; set; }

        public Task<bool> IsAllowedAsync(string userId, ProjectAction action, Guid? projectId,
            CancellationToken cancellationToken = default)
        {
            Calls.Add((userId, action, projectId));
            return Failure is null ? Task.FromResult(allowed) : Task.FromException<bool>(Failure);
        }
    }

    /// <summary>In-memory store that also remembers which searches reached it.</summary>
    private sealed class RecordingRepository : IAuditEventRepository
    {
        private readonly InMemoryAuditEventRepository _inner = new();

        public List<AuditEventQuery> Queries { get; } = new();

        public Task AppendAsync(AuditEvent auditEvent, CancellationToken cancellationToken = default) =>
            _inner.AppendAsync(auditEvent, cancellationToken);

        public Task<AuditEventPage> QueryAsync(AuditEventQuery query, CancellationToken cancellationToken = default)
        {
            Queries.Add(query);
            return _inner.QueryAsync(query, cancellationToken);
        }
    }
}

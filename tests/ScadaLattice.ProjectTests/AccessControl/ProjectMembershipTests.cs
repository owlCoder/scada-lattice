using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using ScadaLattice.Application.Abstractions;
using ScadaLattice.Application.AccessControl;
using ScadaLattice.Application.Exceptions;
using ScadaLattice.Domain.AccessControl;
using ScadaLattice.Domain.Project;
using ScadaLattice.Infrastructure.Development;
using ScadaLattice.Infrastructure.ProjectRepository;
using ScadaLattice.ProjectTests.Repository;
using ScadaLattice.ProjectTests.Support;

namespace ScadaLattice.ProjectTests.AccessControl;

public abstract class ProjectMembershipTests : IAsyncLifetime
{
    protected static readonly Guid A = ProjectAccessDemoSeed.ProjectA;
    protected static readonly Guid B = ProjectAccessDemoSeed.ProjectB;
    private ServiceProvider _services = null!;
    private AsyncServiceScope _scope;
    private IProjectMembershipRepository Memberships => _scope.ServiceProvider.GetRequiredService<IProjectMembershipRepository>();

    protected abstract Task RegisterStorageAsync(IServiceCollection services);

    public async Task InitializeAsync()
    {
        var services = new ServiceCollection();
        await RegisterStorageAsync(services);
        _services = services.BuildServiceProvider(validateScopes: true);
        _scope = _services.CreateAsyncScope();
        await ProjectAccessDemoSeed.SeedAsync(_services);
    }

    public async Task DisposeAsync()
    {
        await _scope.DisposeAsync();
        await _services.DisposeAsync();
    }

    private sealed record Caller(string? UserId) : ICurrentUser;

    private const string CorrelationId = "sc12-membership-test";
    private readonly DevelopmentAccessControlAuditPort _audit = new();

    private async Task ActAsAsync(string? actor, Func<ProjectMembershipService, Task> operation)
    {
        await using var request = _services.CreateAsyncScope();
        var scoped = request.ServiceProvider;
        await operation(new ProjectMembershipService(new Caller(actor),
            scoped.GetRequiredService<IProjectMembershipRepository>(), scoped.GetRequiredService<IUnitOfWork>(),
            _audit, new FixedCorrelation(CorrelationId), TimeProvider.System));
    }

    private AccessControlAuditEvent SingleAuditEvent()
    {
        var auditEvent = Assert.Single(_audit.Events);
        AccessControlAuditRules.AssertValid(auditEvent);
        Assert.Equal(CorrelationId, auditEvent.CorrelationId);
        return auditEvent;
    }

    [Fact]
    public async Task Role_assignment_is_audited_with_previous_and_new_role()
    {
        await ActAsAsync("sc12-engineer", async service =>
        {
            await service.AssignRoleAsync(B, " sc12-viewer ", RoleType.Operator);
            await service.AssignRoleAsync(B, "sc12-viewer", RoleType.Engineer);
        });

        AccessControlAuditRules.AssertAllValid(_audit.Events);
        Assert.Collection(_audit.Events,
            added =>
            {
                Assert.Equal(AccessControlAuditActions.UserRoleAssign, added.Action);
                Assert.Equal(AccessControlAuditOutcomes.Succeeded, added.Outcome);
                Assert.Null(added.Reason);
                Assert.Equal("sc12-engineer", added.ActorId);
                Assert.Equal(B, added.ProjectId);
                Assert.Equal("sc12-viewer", added.ResourceId);
                Assert.Null(added.PreviousState);
                Assert.Equal("""{"role":"operator"}""", added.NewState);
                Assert.Equal(CorrelationId, added.CorrelationId);
            },
            changed =>
            {
                Assert.Equal("""{"role":"operator"}""", changed.PreviousState);
                Assert.Equal("""{"role":"engineer"}""", changed.NewState);
            });
    }

    [Fact]
    public async Task Member_removal_is_audited_with_the_removed_role()
    {
        await ActAsAsync("sc12-engineer", async service =>
        {
            await service.RemoveMemberAsync(B, "sc12-operator");
            await service.RemoveMemberAsync(B, "sc12-operator");
        });

        AccessControlAuditRules.AssertAllValid(_audit.Events);
        Assert.Collection(_audit.Events,
            removed =>
            {
                Assert.Equal(AccessControlAuditActions.UserMemberRemove, removed.Action);
                Assert.Equal(AccessControlAuditOutcomes.Succeeded, removed.Outcome);
                Assert.Equal("sc12-engineer", removed.ActorId);
                Assert.Equal(B, removed.ProjectId);
                Assert.Equal("sc12-operator", removed.ResourceId);
                Assert.Equal("""{"role":"viewer"}""", removed.PreviousState);
                Assert.Null(removed.NewState);
            },
            // Removing someone who is no longer a member still succeeds, with no previous role.
            again =>
            {
                Assert.Equal(AccessControlAuditOutcomes.Succeeded, again.Outcome);
                Assert.Null(again.PreviousState);
            });
    }

    [Fact]
    public async Task Denied_role_change_is_audited_and_leaves_memberships_unchanged()
    {
        await Assert.ThrowsAsync<ForbiddenException>(() => ActAsAsync("sc12-operator",
            service => service.AssignRoleAsync(A, "sc12-operator", RoleType.Administrator)));

        var denied = SingleAuditEvent();
        Assert.Equal(AccessControlAuditActions.UserRoleAssign, denied.Action);
        Assert.Equal(AccessControlAuditOutcomes.Denied, denied.Outcome);
        Assert.Equal("FORBIDDEN", denied.Reason);
        Assert.Equal("sc12-operator", denied.ActorId);
        Assert.Equal(A, denied.ProjectId);
        Assert.Equal("sc12-operator", denied.ResourceId);
        Assert.Null(denied.PreviousState);
        Assert.Null(denied.NewState);
        Assert.Equal(RoleType.Operator, await Memberships.GetRoleAsync("sc12-operator", A));
    }

    [Fact]
    public async Task Denied_member_removal_is_audited()
    {
        await Assert.ThrowsAsync<ForbiddenException>(() => ActAsAsync("sc12-viewer",
            service => service.RemoveMemberAsync(A, "sc12-admin")));

        var denied = SingleAuditEvent();
        Assert.Equal(AccessControlAuditActions.UserMemberRemove, denied.Action);
        Assert.Equal(AccessControlAuditOutcomes.Denied, denied.Outcome);
        Assert.Equal("FORBIDDEN", denied.Reason);
        Assert.Equal(RoleType.Administrator, await Memberships.GetRoleAsync("sc12-admin", A));
    }

    [Fact]
    public async Task Unauthenticated_role_change_is_audited_without_an_actor()
    {
        await Assert.ThrowsAsync<UnauthenticatedException>(() => ActAsAsync(null,
            service => service.AssignRoleAsync(A, "sc12-viewer", RoleType.Administrator)));

        var denied = SingleAuditEvent();
        Assert.Equal(AccessControlAuditOutcomes.Denied, denied.Outcome);
        Assert.Equal("UNAUTHENTICATED", denied.Reason);
        Assert.Null(denied.ActorId);
    }

    [Fact]
    public async Task Role_change_in_a_project_without_membership_is_audited_as_failed()
    {
        await Assert.ThrowsAsync<ProjectNotFoundException>(() => ActAsAsync("sc12-admin",
            service => service.AssignRoleAsync(B, "sc12-viewer", RoleType.Administrator)));

        var failed = SingleAuditEvent();
        Assert.Equal(AccessControlAuditOutcomes.Failed, failed.Outcome);
        Assert.Equal("PROJECT_NOT_FOUND", failed.Reason);
        Assert.Equal(B, failed.ProjectId);
    }

    [Fact]
    public async Task Empty_project_id_is_audited_without_a_project()
    {
        await Assert.ThrowsAsync<ProjectNotFoundException>(() => ActAsAsync("sc12-admin",
            service => service.AssignRoleAsync(Guid.Empty, "sc12-viewer", RoleType.Viewer)));

        var failed = SingleAuditEvent();
        Assert.Equal(AccessControlAuditOutcomes.Failed, failed.Outcome);
        Assert.Null(failed.ProjectId);
    }

    [Fact]
    public async Task Validation_failures_are_audited_with_their_codes()
    {
        await Assert.ThrowsAsync<UserNotFoundException>(() => ActAsAsync("sc12-admin",
            service => service.AssignRoleAsync(A, "missing-user", RoleType.Operator)));
        await Assert.ThrowsAsync<InvalidProjectRoleException>(() => ActAsAsync("sc12-admin",
            service => service.AssignRoleAsync(A, "sc12-viewer", (RoleType)999)));
        await Assert.ThrowsAsync<InvalidExternalUserIdException>(() => ActAsAsync("sc12-admin",
            service => service.AssignRoleAsync(A, "   ", RoleType.Viewer)));

        AccessControlAuditRules.AssertAllValid(_audit.Events);
        Assert.All(_audit.Events, failed => Assert.Equal(AccessControlAuditOutcomes.Failed, failed.Outcome));
        Assert.Equal(["USER_NOT_FOUND", "INVALID_PROJECT_ROLE", "INVALID_USER_ID"],
            _audit.Events.Select(failed => failed.Reason));
        Assert.Equal(["missing-user", "sc12-viewer", null], _audit.Events.Select(failed => failed.ResourceId));
    }

    [Fact]
    public async Task Seed_shows_all_roles_a_different_role_in_B_and_an_absent_membership()
    {
        var projects = await _scope.ServiceProvider.GetRequiredService<IProjectRepository>().ListAsync();
        Assert.Equal(2, projects.Count);
        Assert.All(projects, project => Assert.Equal(1, Assert.Single(project.Versions).Version));
        Assert.Equal(RoleType.Viewer, await Memberships.GetRoleAsync("sc12-viewer", A));
        Assert.Equal(RoleType.Operator, await Memberships.GetRoleAsync("sc12-operator", A));
        Assert.Equal(RoleType.Engineer, await Memberships.GetRoleAsync("sc12-engineer", A));
        Assert.Equal(RoleType.Administrator, await Memberships.GetRoleAsync("sc12-admin", A));
        Assert.Equal(RoleType.Viewer, await Memberships.GetRoleAsync("sc12-operator", B));
        Assert.Equal(RoleType.Administrator, await Memberships.GetRoleAsync("sc12-engineer", B));
        Assert.Null(await Memberships.GetRoleAsync("sc12-viewer", B));
    }

    [Fact]
    public async Task Administrator_can_add_change_and_remove_a_membership_in_one_project()
    {
        await ActAsAsync("sc12-engineer", async service =>
        {
            await service.AssignRoleAsync(B, "sc12-viewer", RoleType.Operator);
            Assert.Equal(RoleType.Operator, await Memberships.GetRoleAsync("sc12-viewer", B));
            await service.AssignRoleAsync(B, "sc12-viewer", RoleType.Engineer);
            await service.AssignRoleAsync(B, "sc12-viewer", RoleType.Engineer);
            await service.RemoveMemberAsync(B, "sc12-operator");
            await service.RemoveMemberAsync(B, "sc12-operator");
        });
        await ProjectAccessDemoSeed.SeedAsync(_services);
        Assert.Equal(RoleType.Engineer, await Memberships.GetRoleAsync("sc12-viewer", B));
        Assert.Null(await Memberships.GetRoleAsync("sc12-operator", B));
        Assert.Equal(RoleType.Viewer, await Memberships.GetRoleAsync("sc12-viewer", A));
        Assert.Equal(RoleType.Operator, await Memberships.GetRoleAsync("sc12-operator", A));
    }

    [Theory]
    [InlineData("sc12-viewer")]
    [InlineData("sc12-operator")]
    [InlineData("sc12-engineer")]
    public async Task Member_cannot_grant_roles_or_remove_other_members(string actor)
    {
        await Assert.ThrowsAsync<ForbiddenException>(() => ActAsAsync(actor,
            service => service.AssignRoleAsync(A, actor, RoleType.Administrator)));
        await Assert.ThrowsAsync<ForbiddenException>(() => ActAsAsync(actor,
            service => service.RemoveMemberAsync(A, "sc12-admin")));
        Assert.Equal(RoleType.Administrator, await Memberships.GetRoleAsync("sc12-admin", A));
    }

    [Fact]
    public async Task Caller_must_be_authenticated_and_have_a_membership_in_the_target_project()
    {
        await Assert.ThrowsAsync<UnauthenticatedException>(() => ActAsAsync(null,
            service => service.AssignRoleAsync(A, "sc12-viewer", RoleType.Administrator)));
        await Assert.ThrowsAsync<ProjectNotFoundException>(() => ActAsAsync("sc12-admin",
            service => service.AssignRoleAsync(B, "sc12-viewer", RoleType.Administrator)));
        Assert.Null(await Memberships.GetRoleAsync("sc12-viewer", B));
    }

    [Fact]
    public async Task Unknown_account_and_invalid_role_leave_memberships_intact()
    {
        await Assert.ThrowsAsync<UserNotFoundException>(() => ActAsAsync("sc12-admin",
            service => service.AssignRoleAsync(A, "missing-user", RoleType.Operator)));
        await Assert.ThrowsAsync<InvalidProjectRoleException>(() => ActAsAsync("sc12-admin",
            service => service.AssignRoleAsync(A, "sc12-viewer", (RoleType)999)));
        Assert.Null(await Memberships.GetRoleAsync("missing-user", A));
        Assert.Equal(RoleType.Viewer, await Memberships.GetRoleAsync("sc12-viewer", A));
    }

    [Fact]
    public async Task Concurrent_administrators_cannot_both_act_on_revoked_roles()
    {
        await ActAsAsync("sc12-admin", service => service.AssignRoleAsync(A, "sc12-viewer", RoleType.Administrator));

        async Task<bool> TryDemoteAsync(string actor, string target)
        {
            try
            {
                await ActAsAsync(actor, service => service.AssignRoleAsync(A, target, RoleType.Viewer));
                return true;
            }
            catch (ForbiddenException)
            {
                return false;
            }
        }

        var results = await Task.WhenAll(TryDemoteAsync("sc12-admin", "sc12-viewer"),
            TryDemoteAsync("sc12-viewer", "sc12-admin"));
        Assert.Single(results, succeeded => succeeded);
        var roles = new[] { await Memberships.GetRoleAsync("sc12-admin", A), await Memberships.GetRoleAsync("sc12-viewer", A) };
        Assert.Contains(RoleType.Administrator, roles);
        Assert.Contains(RoleType.Viewer, roles);
    }
}

public sealed class InMemoryProjectMembershipTests : ProjectMembershipTests
{
    protected override Task RegisterStorageAsync(IServiceCollection services)
    {
        services.AddInMemoryProjectRepository();
        return Task.CompletedTask;
    }
}

public sealed class PostgresProjectMembershipTests(PostgresDatabase database) : ProjectMembershipTests, IClassFixture<PostgresDatabase>
{
    protected override async Task RegisterStorageAsync(IServiceCollection services)
    {
        await using var context = database.CreateContext();
        await context.Projects.Where(project => project.Id == A || project.Id == B).ExecuteDeleteAsync();
        services.AddPostgresProjectRepository(context.Database.GetConnectionString()!);
    }

    [Fact]
    public async Task Schema_enforces_a_single_valid_role_and_both_foreign_keys()
    {
        await using var db = database.CreateContext();
        Assert.Equal(4, await db.Users.CountAsync());
        Assert.Equal(6, await db.ProjectMemberships.CountAsync());

        async Task CheckRejectedAsync(string userId, Guid projectId, int role, string expectedCode)
        {
            var error = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync(
                $"INSERT INTO project_memberships (user_id, project_id, role) VALUES ({userId}, {projectId}, {role})"));
            Assert.Equal(expectedCode, error.SqlState);
        }

        await CheckRejectedAsync("sc12-admin", A, 2, PostgresErrorCodes.UniqueViolation);
        await CheckRejectedAsync("sc12-admin", B, 999, PostgresErrorCodes.CheckViolation);
        await CheckRejectedAsync("missing-user", B, 1, PostgresErrorCodes.ForeignKeyViolation);
        await CheckRejectedAsync("sc12-admin", Guid.NewGuid(), 1, PostgresErrorCodes.ForeignKeyViolation);
    }
}

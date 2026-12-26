using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ScadaLattice.Application.AccessControl;
using ScadaLattice.Domain.AccessControl;
using ScadaLattice.Domain.Project;
using ScadaLattice.Infrastructure.AccessControl;
using ScadaLattice.Infrastructure.ProjectRepository.Postgres;

namespace ScadaLattice.Infrastructure.Development;

public static class ProjectAccessDemoSeed
{
    public static readonly Guid ProjectA = new("00000000-0012-4000-8000-000000000001");
    public static readonly Guid ProjectB = new("00000000-0012-4000-8000-000000000002");

    private const string Viewer = "sc12-viewer";
    private const string Operator = "sc12-operator";
    private const string Engineer = "sc12-engineer";
    private const string Admin = "sc12-admin";

    private sealed record DemoProject(Guid Id, string Name, string OwnerId, (string UserId, RoleType Role)[] Members);

    private static readonly DemoProject[] Projects =
    [
        new(ProjectA, "SC-12 Postrojenje A", Admin,
            [(Viewer, RoleType.Viewer), (Operator, RoleType.Operator), (Engineer, RoleType.Engineer), (Admin, RoleType.Administrator)]),
        new(ProjectB, "SC-12 Postrojenje B", Engineer,
            [(Engineer, RoleType.Administrator), (Operator, RoleType.Viewer)])
    ];

    public static async Task SeedAsync(IServiceProvider services, CancellationToken cancellationToken = default)
    {
        await using var scope = services.CreateAsyncScope();
        var scoped = scope.ServiceProvider;
        var projects = scoped.GetRequiredService<IProjectRepository>();
        var memberships = scoped.GetRequiredService<IProjectMembershipRepository>();
        var transaction = scoped.GetRequiredService<IUnitOfWork>();

        await transaction.ExecuteAsync(async token =>
        {
            await EnsureUsersAsync(scoped, token);
            foreach (var demo in Projects)
            {
                // Seed each project once. Restarting must preserve changed roles and removed members.
                if (await projects.GetAsync(demo.Id, token) is not null)
                {
                    continue;
                }

                var project = ScadaProject.Create(demo.Id, demo.Name, demo.OwnerId, demo.OwnerId,
                    DateTimeOffset.UnixEpoch, ProjectConfigChangeReason.Created);
                await projects.SaveAsync(project, ProjectConfigVersions.NotStored, token);
                foreach (var (userId, role) in demo.Members)
                {
                    var assigned = await memberships.AssignRoleAsync(new ProjectMembership(userId, demo.Id, role), token);
                    if (!assigned)
                    {
                        throw new InvalidOperationException("A demo membership refers to a missing user.");
                    }
                }
            }
        }, cancellationToken);
    }

    private static async Task EnsureUsersAsync(IServiceProvider services, CancellationToken token)
    {
        var userIds = Projects.SelectMany(project => project.Members)
            .Select(member => member.UserId).Distinct(StringComparer.Ordinal);
        var db = services.GetService<ProjectDbContext>();
        if (db is not null)
        {
            // Two development hosts can start against the same database.
            await db.Database.ExecuteSqlRawAsync("LOCK TABLE users IN SHARE ROW EXCLUSIVE MODE", token);
            foreach (var id in userIds)
            {
                await db.Database.ExecuteSqlInterpolatedAsync(
                    $"INSERT INTO users (id) VALUES ({id}) ON CONFLICT (id) DO NOTHING", token);
            }
            return;
        }

        var memory = services.GetRequiredService<InMemoryProjectMembershipRepository>();
        foreach (var id in userIds)
        {
            await memory.AddUserAsync(new User(id), token);
        }
    }
}

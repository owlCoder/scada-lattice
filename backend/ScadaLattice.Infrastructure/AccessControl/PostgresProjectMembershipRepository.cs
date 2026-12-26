using Microsoft.EntityFrameworkCore;
using ScadaLattice.Application.AccessControl;
using ScadaLattice.Domain.AccessControl;
using ScadaLattice.Infrastructure.ProjectRepository.Postgres;

namespace ScadaLattice.Infrastructure.AccessControl;

public sealed class PostgresProjectMembershipRepository(ProjectDbContext context) : IProjectMembershipRepository
{
    public Task<RoleType?> GetRoleAsync(string userId, Guid projectId, CancellationToken cancellationToken = default) =>
        context.ProjectMemberships.AsNoTracking()
            .Where(row => row.UserId == userId && row.ProjectId == projectId)
            .Select(row => (RoleType?)row.Role)
            .SingleOrDefaultAsync(cancellationToken);

    public Task LockProjectAsync(Guid projectId, CancellationToken cancellationToken = default)
    {
        if (context.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Membership changes require a project transaction.");
        }

        return context.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT id FROM projects WHERE id = {projectId} FOR UPDATE", cancellationToken);
    }

    public async Task<bool> AssignRoleAsync(ProjectMembership membership, CancellationToken cancellationToken = default)
    {
        var affected = await context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO project_memberships (user_id, project_id, role)
            SELECT id, {membership.ProjectId}, {(int)membership.Role} FROM users WHERE id = {membership.UserId}
            ON CONFLICT (user_id, project_id) DO UPDATE SET role = EXCLUDED.role
            """, cancellationToken);
        return affected == 1;
    }

    public async Task<IReadOnlyList<ProjectMembership>> ListAsync(Guid projectId, CancellationToken cancellationToken = default) =>
        await context.ProjectMemberships.AsNoTracking()
            .Where(row => row.ProjectId == projectId)
            .OrderBy(row => row.UserId)
            .ToListAsync(cancellationToken);

    public Task RemoveAsync(string userId, Guid projectId, CancellationToken cancellationToken = default) =>
        context.ProjectMemberships.Where(row => row.UserId == userId && row.ProjectId == projectId)
            .ExecuteDeleteAsync(cancellationToken);
}

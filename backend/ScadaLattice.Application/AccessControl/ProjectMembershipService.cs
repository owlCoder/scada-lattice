using ScadaLattice.Application.Abstractions;
using ScadaLattice.Application.Exceptions;
using ScadaLattice.Domain.AccessControl;
using ScadaLattice.Domain.Project;

namespace ScadaLattice.Application.AccessControl;

public sealed class ProjectMembershipService(
    ICurrentUser currentUser,
    IProjectMembershipRepository memberships,
    IUnitOfWork unitOfWork)
{
    /// <summary>Members of the project and their roles, for its administrators.</summary>
    public async Task<IReadOnlyList<ProjectMembership>> ListMembersAsync(Guid projectId,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var actorId = RequireActor();
        await RequirePermissionAsync(actorId, projectId, Permission.ProjectAdminister, cancellationToken);
        return await memberships.ListAsync(projectId, cancellationToken);
    }

    public Task AssignRoleAsync(Guid projectId, string userId, RoleType role, CancellationToken cancellationToken = default) =>
        ChangeAsync(projectId, Permission.UserAssignRole, async token =>
        {
            var membership = new ProjectMembership(userId, projectId, role);
            if (role != RoleType.Administrator)
            {
                await KeepAnAdministratorAsync(projectId, membership.UserId, token);
            }

            if (!await memberships.AssignRoleAsync(membership, token))
            {
                throw new UserNotFoundException();
            }
        }, cancellationToken);

    public Task RemoveMemberAsync(Guid projectId, string userId, CancellationToken cancellationToken = default) =>
        ChangeAsync(projectId, Permission.ProjectMemberRemove, async token =>
        {
            var normalized = ExternalUserIdRules.Normalize(userId);
            await KeepAnAdministratorAsync(projectId, normalized, token);
            await memberships.RemoveAsync(normalized, projectId, token);
        }, cancellationToken);

    private Task ChangeAsync(Guid projectId, Permission permission, Func<CancellationToken, Task> change,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var actorId = RequireActor();

        return unitOfWork.ExecuteAsync(async token =>
        {
            // A revocation and a write authorized by that role must have a single order.
            await memberships.LockProjectAsync(projectId, token);
            await RequirePermissionAsync(actorId, projectId, permission, token);
            await change(token);
        }, cancellationToken);
    }

    private string RequireActor()
    {
        var actorId = currentUser.UserId;
        if (string.IsNullOrWhiteSpace(actorId))
        {
            throw new UnauthenticatedException();
        }

        return actorId;
    }

    private async Task RequirePermissionAsync(string actorId, Guid projectId, Permission permission,
        CancellationToken cancellationToken)
    {
        var role = await memberships.GetRoleAsync(actorId, projectId, cancellationToken);
        if (role is null)
        {
            throw new ProjectNotFoundException(projectId);
        }

        if (!RolePermissions.Allows(role, permission))
        {
            throw new ForbiddenException();
        }
    }

    /// <summary>Runs under the project lock, so two administrators cannot both step down at the same time.</summary>
    private async Task KeepAnAdministratorAsync(Guid projectId, string userId, CancellationToken cancellationToken)
    {
        var members = await memberships.ListAsync(projectId, cancellationToken);
        var administrators = members.Where(member => member.Role == RoleType.Administrator).ToList();
        if (administrators.Count == 1 && administrators[0].UserId == userId)
        {
            throw new LastProjectAdministratorException();
        }
    }
}

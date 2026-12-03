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
    public Task AssignRoleAsync(Guid projectId, string userId, RoleType role, CancellationToken cancellationToken = default) =>
        ChangeAsync(projectId, Permission.UserAssignRole, async token =>
        {
            var membership = new ProjectMembership(userId, projectId, role);
            if (!await memberships.AssignRoleAsync(membership, token))
            {
                throw new UserNotFoundException();
            }
        }, cancellationToken);

    public Task RemoveMemberAsync(Guid projectId, string userId, CancellationToken cancellationToken = default) =>
        ChangeAsync(projectId, Permission.ProjectMemberRemove,
            token => memberships.RemoveAsync(ExternalUserIdRules.Normalize(userId), projectId, token), cancellationToken);

    private Task ChangeAsync(Guid projectId, Permission permission, Func<CancellationToken, Task> change,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var actorId = currentUser.UserId;
        if (string.IsNullOrWhiteSpace(actorId))
        {
            throw new UnauthenticatedException();
        }

        return unitOfWork.ExecuteAsync(async token =>
        {
            // A revocation and a write authorized by that role must have a single order.
            await memberships.LockProjectAsync(projectId, token);
            var role = await memberships.GetRoleAsync(actorId, projectId, token);
            if (role is null)
            {
                throw new ProjectNotFoundException(projectId);
            }

            if (!RolePermissions.Allows(role, permission))
            {
                throw new ForbiddenException();
            }

            await change(token);
        }, cancellationToken);
    }
}

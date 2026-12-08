using ScadaLattice.Application.Exceptions;
using ScadaLattice.Domain.AccessControl;

namespace ScadaLattice.Application.AccessControl;

public static class ProjectCreatorMembership
{
    /// <summary>
    /// Makes the author of a new project its administrator. Call it in the same unit of work that saves the
    /// project, so a project never exists without an administrator.
    /// </summary>
    public static async Task GrantCreatorAdministratorAsync(
        this IProjectMembershipRepository memberships,
        string userId,
        Guid projectId,
        CancellationToken cancellationToken = default)
    {
        var membership = new ProjectMembership(userId, projectId, RoleType.Administrator);
        if (!await memberships.AssignRoleAsync(membership, cancellationToken))
        {
            // A valid token for an account that no longer exists: roll back instead of leaving an orphan project.
            throw new UnauthenticatedException();
        }
    }
}

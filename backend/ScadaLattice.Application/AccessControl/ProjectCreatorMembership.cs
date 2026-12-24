using ScadaLattice.Domain.AccessControl;

namespace ScadaLattice.Application.AccessControl;

public static class ProjectCreatorMembership
{
    /// <summary>
    /// Makes the author of a new project its administrator. Call it in the same unit of work that saves the
    /// project, so the role is stored together with the project or not at all.
    /// </summary>
    /// <returns>
    /// False when no repository is given (SC-01 used on its own, as in its tests) or the account is unknown,
    /// for example a test user with no local account. The project then has no members, so nobody can open it:
    /// the outcome is a hidden project, never extra access.
    /// </returns>
    public static async Task<bool> GrantCreatorAdministratorAsync(
        this IProjectMembershipRepository? memberships,
        string userId,
        Guid projectId,
        CancellationToken cancellationToken = default)
    {
        if (memberships is null)
        {
            return false;
        }

        var membership = new ProjectMembership(userId, projectId, RoleType.Administrator);
        return await memberships.AssignRoleAsync(membership, cancellationToken);
    }
}

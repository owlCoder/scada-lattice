using ScadaLattice.Domain.AccessControl;

namespace ScadaLattice.Application.AccessControl;

/// <summary>Outcome of a project permission check. The reason decides between 404 and 403.</summary>
public enum ProjectAccess
{
    Allowed,

    /// <summary>The caller has no role in the project, or the project does not exist. Reported as 404.</summary>
    NotAMember,

    /// <summary>The caller is a member, but the role does not grant the permission. Reported as 403.</summary>
    InsufficientRole
}

/// <summary>
/// The single place that decides whether a user may use a permission in a project.
/// The role is read on every call, so a changed or revoked role applies to the next request.
/// The matrix itself lives only in <see cref="RolePermissions"/>.
/// </summary>
public sealed class ProjectAuthorizer(IProjectMembershipRepository memberships)
{
    public async Task<ProjectAccess> CheckAsync(
        string userId,
        Guid projectId,
        Permission permission,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        cancellationToken.ThrowIfCancellationRequested();

        var role = projectId == Guid.Empty
            ? null
            : await memberships.GetRoleAsync(userId, projectId, cancellationToken);

        if (role is null)
        {
            return ProjectAccess.NotAMember;
        }

        return RolePermissions.Allows(role, permission) ? ProjectAccess.Allowed : ProjectAccess.InsufficientRole;
    }
}

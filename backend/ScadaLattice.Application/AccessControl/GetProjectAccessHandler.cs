using ScadaLattice.Application.Abstractions;
using ScadaLattice.Application.Exceptions;
using ScadaLattice.Domain.AccessControl;
using ScadaLattice.Domain.Project;

namespace ScadaLattice.Application.AccessControl;

public sealed record ProjectAccessResult(Guid ProjectId, RoleType Role, IReadOnlyList<Permission> Permissions);

/// <summary>
/// Tells the signed-in user which role and permissions they have in one project, so the UI can
/// disable what they may not do. This is only a hint: every operation is still checked on the server.
/// </summary>
public sealed class GetProjectAccessHandler(ICurrentUser currentUser, IProjectMembershipRepository memberships)
{
    private static readonly Permission[] AllPermissions = Enum.GetValues<Permission>();

    public async Task<ProjectAccessResult> HandleAsync(Guid projectId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var userId = currentUser.UserId;
        if (string.IsNullOrWhiteSpace(userId))
        {
            throw new UnauthenticatedException();
        }

        var role = projectId == Guid.Empty
            ? null
            : await memberships.GetRoleAsync(userId, projectId, cancellationToken);

        // A non-member gets the same answer as for a missing project, so the response does not reveal that it exists.
        if (role is null)
        {
            throw new ProjectNotFoundException(projectId);
        }

        var permissions = AllPermissions.Where(permission => RolePermissions.Allows(role, permission)).ToArray();
        return new ProjectAccessResult(projectId, role.Value, Array.AsReadOnly(permissions));
    }
}

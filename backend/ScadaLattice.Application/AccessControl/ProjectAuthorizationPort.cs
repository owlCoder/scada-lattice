using ScadaLattice.Application.Projects;
using ScadaLattice.Domain.AccessControl;

namespace ScadaLattice.Application.AccessControl;

/// <summary>
/// SC-12 implementation of the SC-01 authorization port. It maps each project action to a permission
/// and asks <see cref="ProjectAuthorizer"/>. The SC-01 handlers decide between 404 and 403 themselves.
/// </summary>
public sealed class ProjectAuthorizationPort(ProjectAuthorizer authorizer) : IProjectAuthorizationPort
{
    public async Task<bool> IsAllowedAsync(
        string userId,
        ProjectAction action,
        Guid? projectId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        cancellationToken.ThrowIfCancellationRequested();

        switch (action)
        {
            // Any signed-in user may start a new project and becomes its administrator.
            case ProjectAction.Create:
            case ProjectAction.Import:
                return true;

            case ProjectAction.Read:
                return await IsAllowedInProjectAsync(userId, projectId, Permission.ProjectRead, cancellationToken);

            // Export and copy hand out the whole configuration, more than a viewer may see.
            case ProjectAction.Export:
            case ProjectAction.Copy:
                return await IsAllowedInProjectAsync(userId, projectId, Permission.ProjectAdminister, cancellationToken);

            // An action added later stays denied until someone maps it here.
            default:
                return false;
        }
    }

    private async Task<bool> IsAllowedInProjectAsync(
        string userId,
        Guid? projectId,
        Permission permission,
        CancellationToken cancellationToken) =>
        projectId is { } id
        && await authorizer.CheckAsync(userId, id, permission, cancellationToken) == ProjectAccess.Allowed;
}

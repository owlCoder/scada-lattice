using Microsoft.AspNetCore.Authorization;
using ScadaLattice.Application.Abstractions;
using ScadaLattice.Application.AccessControl;
using ScadaLattice.Domain.AccessControl;

namespace ScadaLattice.Adapters.Rest.Authorization;

/// <summary>Requirement of a <c>perm:*</c> policy: the caller must hold this permission in the routed project.</summary>
public sealed class ProjectPermissionRequirement(Permission permission) : IAuthorizationRequirement
{
    public Permission Permission { get; } = permission;
}

/// <summary>
/// Decides a <see cref="ProjectPermissionRequirement"/> for an HTTP request. The project comes from the
/// <c>{projectId}</c> route value, never from the body or a header. The decision itself is made by
/// <see cref="ProjectAuthorizer"/>; this class only connects it to ASP.NET Core and records why it denied.
/// </summary>
public sealed class ProjectPermissionHandler(ICurrentUser currentUser, ProjectAuthorizer authorizer)
    : AuthorizationHandler<ProjectPermissionRequirement>
{
    /// <summary>Every endpoint with a <c>perm:*</c> policy names its project with this route parameter.</summary>
    public const string ProjectRouteKey = "projectId";

    protected override async Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        ProjectPermissionRequirement requirement)
    {
        // Without a request there is nothing to decide, and a requirement that is not met stays denied.
        if (context.Resource is not HttpContext http)
        {
            return;
        }

        // The policy also requires a signed-in user, which turns this case into 401.
        var userId = currentUser.UserId;
        if (string.IsNullOrWhiteSpace(userId))
        {
            return;
        }

        http.Items[AuthzItems.Permission] = requirement.Permission;
        if (!Guid.TryParse(http.GetRouteValue(ProjectRouteKey)?.ToString(), out var projectId))
        {
            context.Fail(new AuthorizationFailureReason(this, AuthzFailure.ProjectUnresolved));
            return;
        }

        http.Items[AuthzItems.ProjectId] = projectId;
        var access = await authorizer.CheckAsync(userId, projectId, requirement.Permission, http.RequestAborted);
        switch (access)
        {
            case ProjectAccess.Allowed:
                context.Succeed(requirement);
                break;
            case ProjectAccess.NotAMember:
                context.Fail(new AuthorizationFailureReason(this, AuthzFailure.NotAMember));
                break;
            default:
                context.Fail(new AuthorizationFailureReason(this, AuthzFailure.InsufficientRole));
                break;
        }
    }
}

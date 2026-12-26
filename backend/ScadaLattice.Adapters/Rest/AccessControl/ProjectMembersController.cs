using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ScadaLattice.Adapters.Rest.Authorization;
using ScadaLattice.Adapters.Rest.Errors;
using ScadaLattice.Application.AccessControl;
using ScadaLattice.Domain.AccessControl;

namespace ScadaLattice.Adapters.Rest.AccessControl;

/// <summary>Request body of PUT .../members/{userId}.</summary>
/// <param name="Role">Viewer, Operator, Engineer or Administrator.</param>
public sealed record AssignRoleRequest(string? Role);

public sealed record ProjectMemberResponse(string UserId, string Role);

public sealed record ProjectMembersResponse(IReadOnlyList<ProjectMemberResponse> Members);

/// <summary>
/// Project administrators manage who is a member and with which role. The policy rejects other callers before
/// the action runs; ProjectMembershipService checks again under the project lock, so a role revoked in the
/// meantime cannot be used.
/// </summary>
[ApiController]
[Route("api/v1/projects/{projectId:guid}/members")]
[Produces("application/json")]
public sealed class ProjectMembersController(ProjectMembershipService members) : ControllerBase
{
    [HttpGet]
    [Authorize(Policy = PolicyNames.Prefix + nameof(Permission.ProjectAdminister))]
    [ProducesResponseType(typeof(ProjectMembersResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ProjectMembersResponse>> ListAsync(Guid projectId, CancellationToken cancellationToken)
    {
        var list = await members.ListMembersAsync(projectId, cancellationToken);
        Response.Headers.CacheControl = "no-store";
        return Ok(new ProjectMembersResponse(
            list.Select(member => new ProjectMemberResponse(member.UserId, member.Role.ToString())).ToArray()));
    }

    /// <summary>Adds the user to the project or changes the role. The last administrator cannot be demoted (422).</summary>
    [HttpPut("{userId}")]
    [Authorize(Policy = PolicyNames.Prefix + nameof(Permission.UserAssignRole))]
    [Consumes("application/json")]
    [ProducesResponseType(typeof(ProjectMemberResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<ProjectMemberResponse>> AssignAsync(Guid projectId, string userId,
        [FromBody] AssignRoleRequest request, CancellationToken cancellationToken)
    {
        var role = ParseRole(request.Role);
        await members.AssignRoleAsync(projectId, userId, role, cancellationToken);
        return Ok(new ProjectMemberResponse(userId.Trim(), role.ToString()));
    }

    /// <summary>Removes the user from the project. Removing a non-member changes nothing. The last administrator stays (422).</summary>
    [HttpDelete("{userId}")]
    [Authorize(Policy = PolicyNames.Prefix + nameof(Permission.ProjectMemberRemove))]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> RemoveAsync(Guid projectId, string userId, CancellationToken cancellationToken)
    {
        await members.RemoveMemberAsync(projectId, userId, cancellationToken);
        return NoContent();
    }

    /// <summary>Only role names are accepted: a number such as "4" would bypass the readable contract.</summary>
    private static RoleType ParseRole(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Trim().Any(char.IsDigit)
            || !Enum.TryParse<RoleType>(value.Trim(), ignoreCase: true, out var role) || !Enum.IsDefined(role))
        {
            throw new InvalidProjectRoleException();
        }

        return role;
    }
}

using Microsoft.AspNetCore.Mvc;
using ScadaLattice.Adapters.Rest.Errors;
using ScadaLattice.Application.AccessControl;

namespace ScadaLattice.Adapters.Rest.AccessControl;

[ApiController]
[Route("api/v1/projects/{id:guid}/me")]
[Produces("application/json")]
public sealed class ProjectAccessController : ControllerBase
{
    /// <summary>Returns the caller's role and permissions in the project.</summary>
    /// <remarks>
    /// The UI uses this to disable actions; the server still checks every request.
    /// A project the caller is not a member of is reported as not found.
    /// </remarks>
    [HttpGet]
    [ProducesResponseType(typeof(ProjectAccessResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status500InternalServerError)]
    public async Task<ActionResult<ProjectAccessResponse>> GetAsync(
        Guid id,
        [FromServices] GetProjectAccessHandler getAccess,
        CancellationToken cancellationToken)
    {
        var result = await getAccess.HandleAsync(id, cancellationToken);

        // A role can change at any time, so a stored copy must not be reused.
        Response.Headers.CacheControl = "no-store";
        return Ok(new ProjectAccessResponse(
            result.ProjectId,
            result.Role.ToString(),
            result.Permissions.Select(permission => permission.ToString()).ToArray()));
    }
}

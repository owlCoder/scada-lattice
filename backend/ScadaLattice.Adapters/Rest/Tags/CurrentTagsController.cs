using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ScadaLattice.Adapters.Rest.Authorization;
using ScadaLattice.Adapters.Rest.Errors;
using ScadaLattice.Application.Tags.Storage;
using ScadaLattice.Domain.AccessControl;

namespace ScadaLattice.Adapters.Rest.Tags;

/// <summary>SC-04: tags of a project with their current values, for the live view.</summary>
[ApiController]
[Route("api/v1/projects/{projectId:guid}/tags/current")]
[Produces("application/json")]
public sealed class CurrentTagsController : ControllerBase
{
    private readonly GetCurrentTagsHandler _currentTags;
    private readonly TimeProvider _timeProvider;

    public CurrentTagsController(GetCurrentTagsHandler currentTags, TimeProvider timeProvider)
    {
        _currentTags = currentTags;
        _timeProvider = timeProvider;
    }

    /// <summary>Returns every tag of the project with its current value and quality, ordered by source and key.</summary>
    /// <remarks>instanceId is optional and keeps only the tags of one simulator instance.</remarks>
    [HttpGet]
    [Authorize(Policy = PolicyNames.Prefix + nameof(Permission.ProjectRead))]
    [ProducesResponseType(typeof(CurrentTagsResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<CurrentTagsResponse>> GetAsync(
        Guid projectId,
        [FromQuery] Guid? instanceId,
        CancellationToken cancellationToken)
    {
        var tags = await _currentTags.HandleAsync(projectId, instanceId, cancellationToken);
        // The values change every second, so a stored copy must not be reused.
        Response.Headers.CacheControl = "no-store";
        return Ok(new CurrentTagsResponse(
            projectId,
            _timeProvider.GetUtcNow(),
            tags.Select(CurrentTagResponse.From).ToArray()));
    }
}

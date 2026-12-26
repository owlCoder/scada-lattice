using Microsoft.AspNetCore.Mvc;
using ScadaLattice.Adapters.Rest.Errors;
using ScadaLattice.Application.Audit;

namespace ScadaLattice.Adapters.Rest.Events;

[ApiController]
[Route("api/v1/events")]
[Produces("application/json")]
public sealed class EventsController : ControllerBase
{
    /// <summary>Returns one page of a visible project's audit events, newest first.</summary>
    /// <remarks>projectId is required. All other filters are optional and combined with AND.</remarks>
    [HttpGet]
    [ProducesResponseType(typeof(SearchEventsResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status500InternalServerError)]
    public async Task<ActionResult<SearchEventsResponse>> SearchAsync(
        [FromQuery] SearchEventsRequest request,
        [FromServices] SearchAuditEventsHandler searchEvents,
        CancellationToken cancellationToken)
    {
        var page = await searchEvents.HandleAsync(request.ToQuery(), cancellationToken);
        return Ok(SearchEventsResponse.From(page));
    }
}


using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using ScadaLattice.Adapters.Rest.Errors;
using ScadaLattice.Application.Simulators;
using ScadaLattice.Domain.Simulators;

namespace ScadaLattice.Adapters.Rest.Simulators;

[ApiController]
[Route("api/v1/instances/{id:guid}")]
[Produces("application/json")]
[Consumes("application/json")]
[ProducesResponseType(typeof(LifecycleResponse), StatusCodes.Status200OK)]
[ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
[ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status401Unauthorized)]
[ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status403Forbidden)]
[ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
[ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status409Conflict)]
[ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status422UnprocessableEntity)]
[ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status503ServiceUnavailable)]
[ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status500InternalServerError)]
public sealed class SimulatorLifecycleController : ControllerBase
{
    private readonly ILifecycleHandler _handler;

    public SimulatorLifecycleController(ILifecycleHandler handler)
    {
        _handler = handler ?? throw new ArgumentNullException(nameof(handler));
    }

    /// <summary>Starts a ready simulator instance.</summary>
    [HttpPost("start")]
    public Task<ActionResult<LifecycleResponse>> StartAsync(
        Guid id,
        [FromQuery, BindRequired] Guid projectId,
        [FromBody] LifecycleRequest request,
        CancellationToken cancellationToken) =>
        ExecuteAsync(
            id, projectId, request,
            LifecycleOperation.Start, cancellationToken);

    /// <summary>Pauses a running simulator instance.</summary>
    [HttpPost("pause")]
    public Task<ActionResult<LifecycleResponse>> PauseAsync(
        Guid id,
        [FromQuery, BindRequired] Guid projectId,
        [FromBody] LifecycleRequest request,
        CancellationToken cancellationToken) =>
        ExecuteAsync(
            id, projectId, request,
            LifecycleOperation.Pause, cancellationToken);

    /// <summary>Resumes a paused simulator instance.</summary>
    [HttpPost("resume")]
    public Task<ActionResult<LifecycleResponse>> ResumeAsync(
        Guid id,
        [FromQuery, BindRequired] Guid projectId,
        [FromBody] LifecycleRequest request,
        CancellationToken cancellationToken) =>
        ExecuteAsync(
            id, projectId, request,
            LifecycleOperation.Resume, cancellationToken);

    /// <summary>Stops a running or paused simulator instance.</summary>
    [HttpPost("stop")]
    public Task<ActionResult<LifecycleResponse>> StopAsync(
        Guid id,
        [FromQuery, BindRequired] Guid projectId,
        [FromBody] LifecycleRequest request,
        CancellationToken cancellationToken) =>
        ExecuteAsync(
            id, projectId, request,
            LifecycleOperation.Stop, cancellationToken);

    /// <summary>Resets an eligible simulator instance to its initial state.</summary>
    [HttpPost("reset")]
    public Task<ActionResult<LifecycleResponse>> ResetAsync(
        Guid id,
        [FromQuery, BindRequired] Guid projectId,
        [FromBody] LifecycleRequest request,
        CancellationToken cancellationToken) =>
        ExecuteAsync(
            id, projectId, request,
            LifecycleOperation.Reset, cancellationToken);

    private async Task<ActionResult<LifecycleResponse>> ExecuteAsync(
        Guid id,
        Guid projectId,
        LifecycleRequest request,
        LifecycleOperation operation,
        CancellationToken cancellationToken)
    {
        if (id == Guid.Empty)
        {
            throw new InvalidInstanceException(
                "instanceId", "Instance identifier must not be empty.");
        }

        if (projectId == Guid.Empty)
        {
            throw new InvalidInstanceException(
                "projectId", "Project identifier must not be empty.");
        }

        var command = new LifecycleCommand(
            projectId,
            id,
            request.ExpectedStateVersion);

        var result = await _handler.HandleAsync(
            command, operation, cancellationToken);

        return Ok(new LifecycleResponse(
            result.InstanceId,
            result.State.ToString().ToUpperInvariant(),
            result.StateVersion,
            result.SimulatedAt.TotalSeconds));
    }
}

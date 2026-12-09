using Microsoft.AspNetCore.Mvc;
using ScadaLattice.Adapters.Rest.Errors;
using ScadaLattice.Application.Simulators;

namespace ScadaLattice.Adapters.Rest.Simulators;

/// <summary>SC-02: simulator definitions and the simulator instances of a project.</summary>
[ApiController]
[Route("api/v1/simulators")]
[Produces("application/json")]
public sealed class SimulatorsController : ControllerBase
{
    private readonly SimulatorAccess _access;
    private readonly ISimulatorCatalog _catalog;
    private readonly RegisterInstanceHandler _register;
    private readonly ListInstancesHandler _list;
    private readonly RemoveInstanceHandler _remove;

    public SimulatorsController(
        SimulatorAccess access,
        ISimulatorCatalog catalog,
        RegisterInstanceHandler register,
        ListInstancesHandler list,
        RemoveInstanceHandler remove)
    {
        _access = access;
        _catalog = catalog;
        _register = register;
        _list = list;
        _remove = remove;
    }

    /// <summary>Returns the manifests of the simulators that can be registered.</summary>
    [HttpGet("definitions")]
    [ProducesResponseType(typeof(ListDefinitionsResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status401Unauthorized)]
    public ActionResult<ListDefinitionsResponse> ListDefinitions()
    {
        _access.RequireUser();
        var definitions = _catalog.List().Select(SimulatorResponseMapper.ToResponse).ToArray();
        return Ok(new ListDefinitionsResponse(definitions));
    }

    /// <summary>Registers a simulator instance in a project. The new instance is in state READY.</summary>
    /// <remarks>A rejected request stores nothing: no instance, no tags and no new project version.</remarks>
    [HttpPost("instances")]
    [Consumes("application/json")]
    [ProducesResponseType(typeof(RegisterInstanceResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<RegisterInstanceResponse>> RegisterAsync(
        [FromBody] RegisterInstanceRequest request,
        CancellationToken cancellationToken)
    {
        // The user comes from the security context, never from the body.
        var userId = await _access.RequireProjectAsync(request.ProjectId, cancellationToken);
        var result = await _register.HandleAsync(
            new RegisterInstanceCommand(
                request.ProjectId,
                request.DefinitionId,
                request.Name,
                request.Parameters,
                request.SchemaVersion,
                userId),
            cancellationToken);

        var response = new RegisterInstanceResponse(
            result.InstanceId,
            SimulatorResponseMapper.Token(result.State),
            result.StateVersion,
            result.ProjectConfigVersion,
            result.Tags.Select(SimulatorResponseMapper.ToResponse).ToArray());
        return StatusCode(StatusCodes.Status201Created, response);
    }

    /// <summary>Returns the simulator instances of a project, ordered by name.</summary>
    [HttpGet("instances")]
    [ProducesResponseType(typeof(ListInstancesResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ListInstancesResponse>> ListAsync(
        [FromQuery] Guid projectId,
        CancellationToken cancellationToken)
    {
        await _access.RequireProjectAsync(projectId, cancellationToken);
        var instances = await _list.HandleAsync(projectId, cancellationToken);
        return Ok(new ListInstancesResponse(instances.Select(SimulatorResponseMapper.ToResponse).ToArray()));
    }

    /// <summary>Removes a simulator instance and its tags from a project.</summary>
    [HttpDelete("instances/{instanceId:guid}")]
    [ProducesResponseType(typeof(RemoveInstanceResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<RemoveInstanceResponse>> RemoveAsync(
        Guid instanceId,
        [FromQuery] Guid projectId,
        CancellationToken cancellationToken)
    {
        var userId = await _access.RequireProjectAsync(projectId, cancellationToken);
        var result = await _remove.HandleAsync(
            new RemoveInstanceCommand(projectId, instanceId, userId),
            cancellationToken);
        return Ok(new RemoveInstanceResponse(result.InstanceId, result.ProjectConfigVersion, result.RemovedTagCount));
    }
}
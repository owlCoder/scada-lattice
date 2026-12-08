using Microsoft.AspNetCore.Mvc;
using ScadaLattice.Adapters.Rest.Errors;
using ScadaLattice.Application.Abstractions;
using ScadaLattice.Application.Commands;
using ScadaLattice.Application.Exceptions;
using ScadaLattice.Domain.Commands;

namespace ScadaLattice.Adapters.Rest.Commands;

[ApiController]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/v1/projects/{projectId:guid}")]
public sealed class CommandsController(
    ExecuteSimulatorCommandHandler execute,
    GetCommandExecutionsHandler history,
    ListCommandTargetsHandler targets,
    ICorrelationContext correlation) : ControllerBase
{
    private const string Commands = "instances/{instanceId:guid}/commands";

    [HttpPost(Commands)]
    [ProducesResponseType<ExecuteCommandResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType<ApiErrorResponse>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<ExecuteCommandResponse>> ExecuteAsync(
        Guid projectId, Guid instanceId, ExecuteCommandRequest request, CancellationToken cancellationToken)
    {
        var correlationId = SetCorrelationHeader();
        try
        {
            var result = await execute.HandleAsync(new ExecuteSimulatorCommand(
                projectId, instanceId, request.CommandId, request.ReadArguments(), request.IdempotencyKey,
                request.ExpectedStateVersion), cancellationToken);
            return Ok(new ExecuteCommandResponse(
                result.CommandExecutionId, "SUCCEEDED", result.StateVersion!.Value, correlationId));
        }
        catch (InvalidIdempotencyKeyException exception)
        {
            // Project operations use a header. Commands use a field in the JSON body.
            return BadRequest(new ApiErrorResponse(new ApiError(
                "VALIDATION_ERROR", exception.Message, correlationId,
                new Dictionary<string, object?> { ["domainCode"] = exception.Code, ["field"] = "idempotencyKey" })));
        }
        catch (IdempotencyConflictException exception)
        {
            return Conflict(new ApiErrorResponse(new ApiError(
                "CONFLICT", exception.Message, correlationId,
                new Dictionary<string, object?> { ["domainCode"] = exception.Code })));
        }
        catch (CommandRejectedException exception) when (exception.Code == CommandReasonCodes.StateVersionConflict)
        {
            var (status, error) = CommandApiErrors.Map(exception, correlationId, request.ExpectedStateVersion);
            return StatusCode(status, error);
        }
    }

    [HttpGet(Commands)]
    public async Task<ActionResult<CommandHistoryResponse>> ListExecutionsAsync(
        Guid projectId, Guid instanceId, CancellationToken cancellationToken,
        [FromQuery] int page = 1, [FromQuery] int pageSize = CommandExecutionPage.DefaultPageSize)
    {
        SetCorrelationHeader();
        var result = await history.ListAsync(new GetCommandExecutionsQuery(projectId, instanceId, page, pageSize),
            cancellationToken);
        return Ok(new CommandHistoryResponse(result.Items.Select(CommandExecutionResponse.From).ToArray(),
            result.Page, result.PageSize, result.TotalCount));
    }

    [HttpGet(Commands + "/{executionId:guid}")]
    public async Task<ActionResult<CommandExecutionResponse>> GetExecutionAsync(
        Guid projectId, Guid instanceId, Guid executionId, CancellationToken cancellationToken)
    {
        SetCorrelationHeader();
        var result = await history.GetAsync(new GetCommandExecutionQuery(projectId, instanceId, executionId),
            cancellationToken);
        return Ok(CommandExecutionResponse.From(result));
    }

    [HttpGet("command-targets")]
    public async Task<ActionResult<IReadOnlyList<CommandTargetResponse>>> ListTargetsAsync(
        Guid projectId, CancellationToken cancellationToken)
    {
        SetCorrelationHeader();
        var result = await targets.HandleAsync(projectId, cancellationToken);
        return Ok(result.Select(CommandTargetResponse.From).ToArray());
    }

    private string SetCorrelationHeader()
    {
        var id = correlation.CorrelationId;
        Response.Headers["X-Correlation-ID"] = id;
        return id;
    }
}

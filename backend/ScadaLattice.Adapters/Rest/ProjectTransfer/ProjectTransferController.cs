using Microsoft.AspNetCore.Mvc;
using ScadaLattice.Adapters.Rest.Errors;
using ScadaLattice.Application.ProjectTransfer;

namespace ScadaLattice.Adapters.Rest.ProjectTransfer;

[ApiController]
[Route("api/v1/projects")]
public sealed class ProjectTransferController : ControllerBase
{
    /// <summary>
    /// Server-level body limit for import. It is higher than <see cref="ImportProjectHandler.MaxContentBytes"/> so an
    /// oversized file up to this size is read to the end and answered with a 413 body that browsers can receive.
    /// </summary>
    public const long ServerBodyLimitBytes = 3L * ImportProjectHandler.MaxContentBytes;

    /// <summary>Exports a visible project's configuration as a JSON file.</summary>
    [HttpGet("{id:guid}/export")]
    [Produces("application/json")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> ExportAsync(
        Guid id,
        [FromServices] ExportProjectHandler exportProject,
        CancellationToken cancellationToken)
    {
        var result = await exportProject.HandleAsync(new ExportProjectQuery(id), cancellationToken);
        return File(result.Content, "application/json", result.FileName);
    }

    /// <summary>Creates a new project from an export file sent as the request body.</summary>
    /// <remarks>An Idempotency-Key header is required. Without a name, the project name stored in the file is used.</remarks>
    [HttpPost("import")]
    [Consumes("application/json")]
    [Produces("application/json")]
    [RequestSizeLimit(ServerBodyLimitBytes)]
    [ProducesResponseType(typeof(ImportProjectResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status413PayloadTooLarge)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status500InternalServerError)]
    public async Task<ActionResult<ImportProjectResponse>> ImportAsync(
        [FromServices] ImportProjectHandler importProject,
        CancellationToken cancellationToken,
        [FromQuery] string? name = null,
        [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey = null)
    {
        var key = Request.Headers["Idempotency-Key"].Count > 1 ? null : idempotencyKey;
        var (content, tooLarge) = await ReadBodyAsync(cancellationToken);
        var result = await importProject.HandleAsync(
            new ImportProjectCommand(content, name, key, tooLarge), cancellationToken);

        return Created($"/api/v1/projects/{result.ProjectId:D}",
            new ImportProjectResponse(result.ProjectId, result.ConfigVersion));
    }

    private async Task<(byte[] Content, bool TooLarge)> ReadBodyAsync(CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        var tooLarge = false;
        int read;
        while ((read = await Request.Body.ReadAsync(chunk, cancellationToken)) > 0)
        {
            // An oversized body is drained without being kept, so the client receives the 413 response
            // instead of a reset connection.
            tooLarge = tooLarge || buffer.Length + read > ImportProjectHandler.MaxContentBytes;
            if (!tooLarge)
            {
                buffer.Write(chunk, 0, read);
            }
        }

        return tooLarge ? (Array.Empty<byte>(), true) : (buffer.ToArray(), false);
    }
}

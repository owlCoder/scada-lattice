using Microsoft.AspNetCore.Mvc;
using ScadaLattice.Adapters.Rest.Errors;
using ScadaLattice.Application.Datasets;
using ScadaLattice.Domain.Datasets;

namespace ScadaLattice.Adapters.Rest.Datasets;

/// <summary>SC-11: import a CSV dataset into a project and replay it as tag readings.</summary>
[ApiController]
[Route("api/v1/datasets")]
[Produces("application/json")]
public sealed class DatasetsController : ControllerBase
{
    /// <summary>The largest CSV file the import accepts, 50 MiB.</summary>
    public const long MaxFileBytes = 50L * 1024 * 1024;

    // The form also carries the project and the mapping, so the request may be a little larger than the file.
    private const long MaxRequestBytes = MaxFileBytes + (1024 * 1024);

    private readonly DatasetAccess _access;

    public DatasetsController(DatasetAccess access)
    {
        _access = access;
    }

    /// <summary>Imports a CSV file into a project as a dataset.</summary>
    /// <remarks>
    /// Every value column of the mapping becomes a read-only tag of the dataset. A rejected request stores nothing:
    /// no dataset, no tags, no file and no new project version. Skipped rows and unmapped columns are reported.
    /// </remarks>
    [HttpPost("import")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(MaxRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxRequestBytes)]
    [ProducesResponseType(typeof(ImportDatasetResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status413PayloadTooLarge)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<ImportDatasetResponse>> ImportAsync(
        [FromForm] ImportDatasetForm form,
        [FromServices] ImportDatasetHandler importDataset,
        CancellationToken cancellationToken)
    {
        var user = await _access.RequireProjectAsync(form.ProjectId, cancellationToken);

        if (form.File is null || form.File.Length == 0)
        {
            throw new InvalidDatasetRequestException("file", "A CSV file is required.");
        }

        if (form.File.Length > MaxFileBytes)
        {
            throw new InvalidDatasetRequestException("file", "The CSV file is larger than 50 MiB.");
        }

        var mappings = DatasetMappingDocument.Parse(form.Mapping);

        await using var content = form.File.OpenReadStream();
        var result = await importDataset.HandleAsync(
            new ImportDatasetCommand(form.ProjectId, form.File.FileName, content, mappings, user),
            cancellationToken);

        return Created(
            $"/api/v1/datasets/{result.DatasetId:D}?projectId={form.ProjectId:D}",
            DatasetResponseMapper.ToResponse(result));
    }

    /// <summary>Returns the datasets of a project, oldest import first.</summary>
    [HttpGet]
    [ProducesResponseType(typeof(ListDatasetsResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ListDatasetsResponse>> ListAsync(
        [FromQuery] Guid projectId,
        [FromServices] DatasetQueries datasets,
        CancellationToken cancellationToken)
    {
        await _access.RequireProjectAsync(projectId, cancellationToken);
        var list = await datasets.ListAsync(projectId, cancellationToken);
        return Ok(new ListDatasetsResponse(list.Select(DatasetResponseMapper.ToResponse).ToArray()));
    }

    /// <summary>Returns one dataset of a project with its column mapping.</summary>
    [HttpGet("{datasetId:guid}")]
    [ProducesResponseType(typeof(DatasetResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<DatasetResponse>> GetAsync(
        Guid datasetId,
        [FromQuery] Guid projectId,
        [FromServices] DatasetQueries datasets,
        CancellationToken cancellationToken)
    {
        await _access.RequireProjectAsync(projectId, cancellationToken);
        var dataset = await datasets.GetAsync(projectId, datasetId, cancellationToken);
        return Ok(DatasetResponseMapper.ToResponse(dataset));
    }

    /// <summary>Starts a replay of the dataset: the whole dataset, or the segment between From and To.</summary>
    /// <remarks>
    /// The rows are published as readings of the dataset tags at 1, 10 or 60 times real time. A stopped, finished or
    /// reset replay can be started again; a running or paused one must be stopped first. The file is only read.
    /// </remarks>
    [HttpPost("{datasetId:guid}/replay/start")]
    [Consumes("application/json")]
    [ProducesResponseType(typeof(ReplayStatusResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ReplayStatusResponse>> StartReplayAsync(
        Guid datasetId,
        [FromBody] StartReplayRequest request,
        [FromServices] DatasetReplayService replays,
        CancellationToken cancellationToken)
    {
        await _access.RequireProjectAsync(request.ProjectId, cancellationToken);

        var speed = Speed(request.Speed ?? 1);
        TimeSpan? staleAfter = null;
        if (request.StaleAfterSeconds is { } seconds)
        {
            if (!double.IsFinite(seconds) || seconds <= 0 || seconds > TimeSpan.MaxValue.TotalSeconds)
            {
                throw new InvalidDatasetRequestException("staleAfterSeconds", "The freshness limit must be a positive number of seconds.");
            }

            staleAfter = TimeSpan.FromSeconds(seconds);
        }

        var status = await replays.StartAsync(
            request.ProjectId, datasetId, speed, request.From, request.To, staleAfter, cancellationToken);
        return Ok(DatasetResponseMapper.ToResponse(status));
    }

    /// <summary>Pauses the running replay. The position is kept.</summary>
    [HttpPost("{datasetId:guid}/replay/pause")]
    [ProducesResponseType(typeof(ReplayStatusResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status409Conflict)]
    public Task<ActionResult<ReplayStatusResponse>> PauseReplayAsync(
        Guid datasetId,
        [FromQuery] Guid projectId,
        [FromServices] DatasetReplayService replays,
        CancellationToken cancellationToken) =>
        CommandAsync(projectId, token => replays.PauseAsync(projectId, datasetId, token), cancellationToken);

    /// <summary>Carries on from the row the pause stopped at.</summary>
    [HttpPost("{datasetId:guid}/replay/resume")]
    [ProducesResponseType(typeof(ReplayStatusResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status409Conflict)]
    public Task<ActionResult<ReplayStatusResponse>> ResumeReplayAsync(
        Guid datasetId,
        [FromQuery] Guid projectId,
        [FromServices] DatasetReplayService replays,
        CancellationToken cancellationToken) =>
        CommandAsync(projectId, token => replays.ResumeAsync(projectId, datasetId, token), cancellationToken);

    /// <summary>Stops the replay. What was published stays published, and the file is not changed.</summary>
    [HttpPost("{datasetId:guid}/replay/stop")]
    [ProducesResponseType(typeof(ReplayStatusResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status409Conflict)]
    public Task<ActionResult<ReplayStatusResponse>> StopReplayAsync(
        Guid datasetId,
        [FromQuery] Guid projectId,
        [FromServices] DatasetReplayService replays,
        CancellationToken cancellationToken) =>
        CommandAsync(projectId, token => replays.StopAsync(projectId, datasetId, token), cancellationToken);

    /// <summary>Returns the replay to the beginning of its segment, ready to be started again.</summary>
    [HttpPost("{datasetId:guid}/replay/reset")]
    [ProducesResponseType(typeof(ReplayStatusResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status409Conflict)]
    public Task<ActionResult<ReplayStatusResponse>> ResetReplayAsync(
        Guid datasetId,
        [FromQuery] Guid projectId,
        [FromServices] DatasetReplayService replays,
        CancellationToken cancellationToken) =>
        CommandAsync(projectId, token => replays.ResetAsync(projectId, datasetId, token), cancellationToken);

    /// <summary>Returns the state of the replay and the last reading of each dataset tag.</summary>
    [HttpGet("{datasetId:guid}/replay")]
    [ProducesResponseType(typeof(ReplayStatusResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    public Task<ActionResult<ReplayStatusResponse>> GetReplayAsync(
        Guid datasetId,
        [FromQuery] Guid projectId,
        [FromServices] DatasetReplayService replays,
        CancellationToken cancellationToken) =>
        CommandAsync(projectId, token => replays.GetStatusAsync(projectId, datasetId, token), cancellationToken);

    private async Task<ActionResult<ReplayStatusResponse>> CommandAsync(
        Guid projectId,
        Func<CancellationToken, Task<DatasetReplayStatus>> command,
        CancellationToken cancellationToken)
    {
        await _access.RequireProjectAsync(projectId, cancellationToken);
        var status = await command(cancellationToken);
        return Ok(DatasetResponseMapper.ToResponse(status));
    }

    private static ReplaySpeed Speed(int factor)
    {
        try
        {
            return ReplaySpeed.Of(factor);
        }
        catch (ArgumentOutOfRangeException)
        {
            throw new InvalidDatasetRequestException("speed", "The speed must be 1, 10 or 60.");
        }
    }
}
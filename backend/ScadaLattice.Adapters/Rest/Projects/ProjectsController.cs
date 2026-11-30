using Microsoft.AspNetCore.Mvc;
using ScadaLattice.Adapters.Rest.Errors;
using ScadaLattice.Application.Projects;
using ScadaLattice.Domain.Project;

namespace ScadaLattice.Adapters.Rest.Projects;

[ApiController]
[Route("api/v1/projects")]
[Produces("application/json")]
public sealed class ProjectsController : ControllerBase
{
    private readonly CreateProjectHandler _createProject;

    public ProjectsController(CreateProjectHandler createProject)
    {
        _createProject = createProject ?? throw new ArgumentNullException(nameof(createProject));
    }

    /// <summary>Creates a project with a new identifier and configuration version 1.</summary>
    /// <remarks>An Idempotency-Key header is required. Repeating the same request reuses its result.</remarks>
    [HttpPost]
    [Consumes("application/json")]
    [ProducesResponseType(typeof(CreateProjectResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status500InternalServerError)]
    public async Task<ActionResult<CreateProjectResponse>> CreateAsync(
        [FromBody] CreateProjectRequest request,
        CancellationToken cancellationToken,
        [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey = null)
    {
        // Multiple header values are not a single key; let the use case reject them as invalid input.
        var key = Request.Headers["Idempotency-Key"].Count > 1 ? null : idempotencyKey;
        var result = await _createProject.HandleAsync(new CreateProjectCommand(request.Name, key), cancellationToken);
        var response = new CreateProjectResponse(result.ProjectId, result.ConfigVersion);

        return Created($"/api/v1/projects/{result.ProjectId:D}", response);
    }

    /// <summary>Copies a visible project into a new independent project.</summary>
    /// <remarks>An Idempotency-Key header is required. Repeating the same request reuses its result.</remarks>
    [HttpPost("{id:guid}/copy")]
    [Consumes("application/json")]
    [ProducesResponseType(typeof(CopyProjectResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status500InternalServerError)]
    public async Task<ActionResult<CopyProjectResponse>> CopyAsync(
        Guid id,
        [FromBody] CopyProjectRequest request,
        [FromServices] CopyProjectHandler copyProject,
        CancellationToken cancellationToken,
        [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey = null)
    {
        var key = Request.Headers["Idempotency-Key"].Count > 1 ? null : idempotencyKey;
        var result = await copyProject.HandleAsync(new CopyProjectCommand(id, request.Name, key), cancellationToken);
        return Created($"/api/v1/projects/{result.ProjectId:D}",
            new CopyProjectResponse(result.ProjectId, result.ConfigVersion));
    }

    /// <summary>Returns project summaries visible to the current caller.</summary>
    [HttpGet]
    [ProducesResponseType(typeof(ListProjectsResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status500InternalServerError)]
    public async Task<ActionResult<ListProjectsResponse>> ListAsync(
        [FromServices] ListProjectsHandler listProjects,
        CancellationToken cancellationToken)
    {
        var result = await listProjects.HandleAsync(cancellationToken);
        var projects = result.Projects.Select(project => new ProjectSummaryResponse(
            project.ProjectId,
            project.Name,
            project.ConfigVersion,
            project.Status switch
            {
                ProjectStatus.Active => "Active",
                _ => throw new InvalidOperationException("Unknown project status.")
            },
            project.CreatedAt,
            project.UpdatedAt)).ToArray();

        return Ok(new ListProjectsResponse(Array.AsReadOnly(projects)));
    }

    /// <summary>Returns a visible project's details and configuration history.</summary>
    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(GetProjectResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiErrorResponse), StatusCodes.Status500InternalServerError)]
    public async Task<ActionResult<GetProjectResponse>> GetAsync(
        Guid id,
        [FromServices] GetProjectHandler getProject,
        CancellationToken cancellationToken)
    {
        var result = await getProject.HandleAsync(new GetProjectQuery(id), cancellationToken);
        var versions = result.Versions.Select(version => new ProjectConfigVersionResponse(
            version.Version,
            version.ChangedBy,
            version.OccurredAt,
            version.Reason switch
            {
                ProjectConfigChangeReason.Created => "CREATED",
                ProjectConfigChangeReason.Imported => "IMPORTED",
                ProjectConfigChangeReason.Copied => "COPIED",
                ProjectConfigChangeReason.ConfigChanged => "CONFIG_CHANGED",
                _ => throw new InvalidOperationException("Unknown configuration change reason.")
            })).ToArray();

        var status = result.Status switch
        {
            ProjectStatus.Active => "Active",
            _ => throw new InvalidOperationException("Unknown project status.")
        };
        return Ok(new GetProjectResponse(
            result.ProjectId, result.Name, result.ConfigVersion, status, result.OwnerId,
            result.CreatedAt, result.UpdatedAt, Array.AsReadOnly(versions)));
    }
}

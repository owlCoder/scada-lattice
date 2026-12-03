using ScadaLattice.Application.Abstractions;
using ScadaLattice.Application.Exceptions;
using ScadaLattice.Domain.Project;

namespace ScadaLattice.Application.Projects;

/// <summary>
/// Lists only projects the current caller has permission to read.
/// </summary>
public sealed class ListProjectsHandler
{
    private readonly IProjectRepository _repository;
    private readonly ICurrentUser _currentUser;
    private readonly IProjectAuthorizationPort _authorization;
    private readonly IProjectAuditPort _audit;
    private readonly ICorrelationContext _correlation;
    private readonly TimeProvider _timeProvider;

    public ListProjectsHandler(
        IProjectRepository repository,
        ICurrentUser currentUser,
        IProjectAuthorizationPort authorization,
        IProjectAuditPort audit,
        ICorrelationContext correlation,
        TimeProvider timeProvider)
    {
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
        _currentUser = currentUser ?? throw new ArgumentNullException(nameof(currentUser));
        _authorization = authorization ?? throw new ArgumentNullException(nameof(authorization));
        _audit = audit ?? throw new ArgumentNullException(nameof(audit));
        _correlation = correlation ?? throw new ArgumentNullException(nameof(correlation));
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
    }

    public async Task<ListProjectsResult> HandleAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var userId = _currentUser.UserId;
        if (string.IsNullOrWhiteSpace(userId))
        {
            await WriteAuditAsync(null, "DENIED", UnauthenticatedException.ErrorCode, cancellationToken);
            throw new UnauthenticatedException();
        }

        var projects = await _repository.ListAsync(cancellationToken);
        var visible = new List<ProjectSummaryResult>();
        foreach (var project in projects)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!await _authorization.IsAllowedAsync(userId, ProjectAction.Read, project.Id, cancellationToken))
            {
                continue;
            }

            visible.Add(new ProjectSummaryResult(
                project.Id, project.Name, project.ConfigVersion, project.Status,
                project.CreatedAt, project.UpdatedAt));
        }

        // Preserve repository ordering and expose no count or details of hidden projects.
        var result = new ListProjectsResult(visible.AsReadOnly());
        await WriteAuditAsync(userId, "SUCCEEDED", null, cancellationToken);
        return result;
    }

    private Task WriteAuditAsync(
        string? actorId,
        string outcome,
        string? reason,
        CancellationToken cancellationToken) =>
        _audit.WriteAsync(new ProjectAuditEvent(
            EventId: Guid.NewGuid(),
            OccurredAt: _timeProvider.GetUtcNow(),
            ActorId: actorId,
            Action: "project.list",
            ResourceId: null,
            Outcome: outcome,
            Reason: reason,
            CorrelationId: _correlation.CorrelationId), cancellationToken);
}

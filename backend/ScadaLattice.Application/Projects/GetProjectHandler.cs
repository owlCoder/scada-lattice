using ScadaLattice.Application.Abstractions;
using ScadaLattice.Application.Exceptions;
using ScadaLattice.Domain.Project;

namespace ScadaLattice.Application.Projects;

/// <summary>
/// Reads project details only after checking the caller's project visibility.
/// </summary>
public sealed class GetProjectHandler
{
    private readonly IProjectRepository _repository;
    private readonly ICurrentUser _currentUser;
    private readonly IProjectAuthorizationPort _authorization;
    private readonly IProjectAuditPort _audit;
    private readonly ICorrelationContext _correlation;
    private readonly TimeProvider _timeProvider;

    public GetProjectHandler(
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

    public async Task<GetProjectResult> HandleAsync(
        GetProjectQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        cancellationToken.ThrowIfCancellationRequested();

        var userId = _currentUser.UserId;
        if (string.IsNullOrWhiteSpace(userId))
        {
            await WriteAuditAsync(null, query.ProjectId, "DENIED", UnauthenticatedException.ErrorCode, cancellationToken);
            throw new UnauthenticatedException();
        }

        // Do not read or expose a project's data when the caller cannot see it.
        var allowed = await _authorization.IsAllowedAsync(
            userId, ProjectAction.Read, query.ProjectId, cancellationToken);
        if (!allowed)
        {
            await WriteAuditAsync(userId, query.ProjectId, "DENIED", ForbiddenException.ErrorCode, cancellationToken);
            throw new ProjectNotFoundException(query.ProjectId);
        }

        // Treat an empty identifier like a missing resource, without querying the repository.
        var project = query.ProjectId == Guid.Empty
            ? null
            : await _repository.GetAsync(query.ProjectId, cancellationToken);
        if (project is null)
        {
            await WriteAuditAsync(userId, query.ProjectId, "FAILED", ProjectNotFoundException.ErrorCode, cancellationToken);
            throw new ProjectNotFoundException(query.ProjectId);
        }

        var versions = project.Versions.Select(version => new ProjectConfigVersionResult(
            version.Version, version.ChangedBy, version.OccurredAt, version.Reason)).ToArray();
        var result = new GetProjectResult(
            project.Id, project.Name, project.ConfigVersion, project.Status, project.Ownership.UserId,
            project.CreatedAt, project.UpdatedAt, Array.AsReadOnly(versions));

        await WriteAuditAsync(userId, project.Id, "SUCCEEDED", null, cancellationToken);
        return result;
    }

    private Task WriteAuditAsync(
        string? actorId,
        Guid projectId,
        string outcome,
        string? reason,
        CancellationToken cancellationToken) =>
        _audit.WriteAsync(new ProjectAuditEvent(
            EventId: Guid.NewGuid(),
            OccurredAt: _timeProvider.GetUtcNow(),
            ActorId: actorId,
            Action: "project.get",
            ResourceId: projectId,
            Outcome: outcome,
            Reason: reason,
            CorrelationId: _correlation.CorrelationId), cancellationToken);
}

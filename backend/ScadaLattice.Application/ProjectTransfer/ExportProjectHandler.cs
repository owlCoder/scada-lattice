using ScadaLattice.Application.Abstractions;
using ScadaLattice.Application.Exceptions;
using ScadaLattice.Application.Projects;
using ScadaLattice.Domain.Project;

namespace ScadaLattice.Application.ProjectTransfer;

/// <summary>
/// Exports a project's configuration after checking that the caller may read and export it.
/// </summary>
public sealed class ExportProjectHandler
{
    private readonly IProjectRepository _repository;
    private readonly ICurrentUser _currentUser;
    private readonly IProjectAuthorizationPort _authorization;
    private readonly IProjectAuditPort _audit;
    private readonly ICorrelationContext _correlation;
    private readonly TimeProvider _timeProvider;
    private readonly ProjectTransferService _transfer;

    public ExportProjectHandler(
        IProjectRepository repository,
        ICurrentUser currentUser,
        IProjectAuthorizationPort authorization,
        IProjectAuditPort audit,
        ICorrelationContext correlation,
        TimeProvider timeProvider,
        ProjectTransferService transfer)
    {
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
        _currentUser = currentUser ?? throw new ArgumentNullException(nameof(currentUser));
        _authorization = authorization ?? throw new ArgumentNullException(nameof(authorization));
        _audit = audit ?? throw new ArgumentNullException(nameof(audit));
        _correlation = correlation ?? throw new ArgumentNullException(nameof(correlation));
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
        _transfer = transfer ?? throw new ArgumentNullException(nameof(transfer));
    }

    public async Task<ExportProjectResult> HandleAsync(
        ExportProjectQuery query,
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

        if (!await _authorization.IsAllowedAsync(userId, ProjectAction.Read, query.ProjectId, cancellationToken))
        {
            await WriteAuditAsync(userId, query.ProjectId, "DENIED", ForbiddenException.ErrorCode, cancellationToken);
            throw new ProjectNotFoundException(query.ProjectId);
        }

        if (!await _authorization.IsAllowedAsync(userId, ProjectAction.Export, query.ProjectId, cancellationToken))
        {
            await WriteAuditAsync(userId, query.ProjectId, "DENIED", ForbiddenException.ErrorCode, cancellationToken);
            throw new ForbiddenException();
        }

        var project = query.ProjectId == Guid.Empty
            ? null
            : await _repository.GetAsync(query.ProjectId, cancellationToken);
        if (project is null)
        {
            await WriteAuditAsync(userId, query.ProjectId, "FAILED", ProjectNotFoundException.ErrorCode, cancellationToken);
            throw new ProjectNotFoundException(query.ProjectId);
        }

        var snapshot = await _transfer.CreateSnapshotAsync(project, cancellationToken);
        var result = new ExportProjectResult(
            ProjectExportDocumentWriter.Write(snapshot),
            $"project-{project.Id:D}.json");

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
            Action: "project.export",
            ResourceId: projectId,
            Outcome: outcome,
            Reason: reason,
            CorrelationId: _correlation.CorrelationId), cancellationToken);
}

using System.Security.Cryptography;
using System.Text;
using ScadaLattice.Application.Abstractions;
using ScadaLattice.Application.AccessControl;
using ScadaLattice.Application.Exceptions;
using ScadaLattice.Domain.Project;

namespace ScadaLattice.Application.Projects;

/// <summary>
/// Creates a project after checking the caller's identity and permission.
/// </summary>
public sealed class CreateProjectHandler
{
    private readonly IProjectRepository _repository;
    private readonly ICurrentUser _currentUser;
    private readonly IProjectAuthorizationPort _authorization;
    private readonly IProjectAuditPort _audit;
    private readonly ICorrelationContext _correlation;
    private readonly TimeProvider _timeProvider;
    private readonly IProjectIdempotencyPort _idempotency;
    private readonly IProjectMembershipRepository? _memberships;

    public CreateProjectHandler(
        IProjectRepository repository,
        ICurrentUser currentUser,
        IProjectAuthorizationPort authorization,
        IProjectAuditPort audit,
        ICorrelationContext correlation,
        TimeProvider timeProvider,
        IProjectIdempotencyPort idempotency,
        IProjectMembershipRepository? memberships = null)
    {
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
        _currentUser = currentUser ?? throw new ArgumentNullException(nameof(currentUser));
        _authorization = authorization ?? throw new ArgumentNullException(nameof(authorization));
        _audit = audit ?? throw new ArgumentNullException(nameof(audit));
        _correlation = correlation ?? throw new ArgumentNullException(nameof(correlation));
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
        _idempotency = idempotency ?? throw new ArgumentNullException(nameof(idempotency));
        // SC-12: the author becomes the project's administrator. Optional, so SC-01 also runs on its own.
        _memberships = memberships;
    }

    public async Task<CreateProjectResult> HandleAsync(
        CreateProjectCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        cancellationToken.ThrowIfCancellationRequested();

        var userId = _currentUser.UserId;
        if (string.IsNullOrWhiteSpace(userId))
        {
            await WriteAuditAsync(null, null, "DENIED", UnauthenticatedException.ErrorCode, cancellationToken);
            throw new UnauthenticatedException();
        }

        var allowed = await _authorization.IsAllowedAsync(
            userId, ProjectAction.Create, projectId: null, cancellationToken: cancellationToken);
        if (!allowed)
        {
            await WriteAuditAsync(userId, null, "DENIED", ForbiddenException.ErrorCode, cancellationToken);
            throw new ForbiddenException();
        }

        CreateProjectResult result;
        try
        {
            var key = IdempotencyKeyRules.Require(command.IdempotencyKey);
            var name = ProjectNameRules.Normalize(command.Name);
            var fingerprint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(name)));

            // Identity and permission are checked above even when the port returns a previous result.
            result = await _idempotency.ExecuteAsync(
                userId,
                ProjectAction.Create,
                key,
                fingerprint,
                token => CreateAndSaveAsync(name, userId, token),
                cancellationToken);
        }
        catch (Exception exception) when (exception is ProjectException
            or InvalidIdempotencyKeyException or IdempotencyConflictException)
        {
            var reason = exception switch
            {
                ProjectException projectError => projectError.Code,
                InvalidIdempotencyKeyException invalidKey => invalidKey.Code,
                IdempotencyConflictException conflict => conflict.Code,
                _ => throw new InvalidOperationException("Unexpected project rejection type.")
            };
            await WriteAuditAsync(userId, null, "FAILED", reason, cancellationToken);
            throw;
        }

        // The result is already recorded: retrying after an audit delivery failure reuses this project.
        // Each successful request, including a replay, has its own audit event and correlation identifier.
        await WriteAuditAsync(userId, result.ProjectId, "SUCCEEDED", null, cancellationToken);
        return result;
    }

    private async Task<CreateProjectResult> CreateAndSaveAsync(
        string name,
        string userId,
        CancellationToken cancellationToken)
    {
        var project = ScadaProject.Create(
            Guid.NewGuid(),
            name,
            ownerId: userId,
            actorId: userId,
            createdAtUtc: _timeProvider.GetUtcNow(),
            origin: ProjectConfigChangeReason.Created);

        await _repository.SaveAsync(project, ProjectConfigVersions.NotStored, cancellationToken);
        await _memberships.GrantCreatorAdministratorAsync(userId, project.Id, cancellationToken);
        return new CreateProjectResult(project.Id, project.ConfigVersion);
    }

    private Task WriteAuditAsync(
        string? actorId,
        Guid? resourceId,
        string outcome,
        string? reason,
        CancellationToken cancellationToken)
    {
        var auditEvent = new ProjectAuditEvent(
            EventId: Guid.NewGuid(),
            OccurredAt: _timeProvider.GetUtcNow(),
            ActorId: actorId,
            Action: "project.create",
            ResourceId: resourceId,
            Outcome: outcome,
            Reason: reason,
            CorrelationId: _correlation.CorrelationId);

        return _audit.WriteAsync(auditEvent, cancellationToken);
    }
}

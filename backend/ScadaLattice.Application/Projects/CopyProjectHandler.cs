using System.Security.Cryptography;
using System.Text;
using ScadaLattice.Application.Abstractions;
using ScadaLattice.Application.AccessControl;
using ScadaLattice.Application.Exceptions;
using ScadaLattice.Application.ProjectTransfer;
using ScadaLattice.Domain.Project;

namespace ScadaLattice.Application.Projects;

public sealed class CopyProjectHandler
{
    private readonly IProjectRepository _repository;
    private readonly ICurrentUser _currentUser;
    private readonly IProjectAuthorizationPort _authorization;
    private readonly IProjectAuditPort _audit;
    private readonly ICorrelationContext _correlation;
    private readonly TimeProvider _timeProvider;
    private readonly IProjectIdempotencyPort _idempotency;
    private readonly IProjectMembershipRepository? _memberships;
    private readonly IProjectConfigurationCopyPort? _configuration;

    public CopyProjectHandler(
        IProjectRepository repository, ICurrentUser currentUser,
        IProjectAuthorizationPort authorization, IProjectAuditPort audit,
        ICorrelationContext correlation, TimeProvider timeProvider,
        IProjectIdempotencyPort idempotency, IProjectConfigurationCopyPort? configuration = null,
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
        // Missing transfer integration must not prevent identity/permission checks from executing.
        _configuration = configuration;
    }

    public async Task<CopyProjectResult> HandleAsync(CopyProjectCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        cancellationToken.ThrowIfCancellationRequested();
        var userId = _currentUser.UserId;
        if (string.IsNullOrWhiteSpace(userId))
        {
            await AuditAsync(null, command.SourceProjectId, "DENIED", UnauthenticatedException.ErrorCode, cancellationToken);
            throw new UnauthenticatedException();
        }

        // Recheck permissions on every request, including a replay of an earlier result.
        if (!await _authorization.IsAllowedAsync(userId, ProjectAction.Read, command.SourceProjectId, cancellationToken))
        {
            await AuditAsync(userId, command.SourceProjectId, "DENIED", ForbiddenException.ErrorCode, cancellationToken);
            throw new ProjectNotFoundException(command.SourceProjectId);
        }

        if (!await _authorization.IsAllowedAsync(userId, ProjectAction.Copy, command.SourceProjectId, cancellationToken)
            || !await _authorization.IsAllowedAsync(userId, ProjectAction.Create, null, cancellationToken))
        {
            await AuditAsync(userId, command.SourceProjectId, "DENIED", ForbiddenException.ErrorCode, cancellationToken);
            throw new ForbiddenException();
        }

        CopyProjectResult result;
        try
        {
            var key = IdempotencyKeyRules.Require(command.IdempotencyKey);
            var name = ProjectNameRules.Normalize(command.Name);
            var fingerprint = Convert.ToHexString(SHA256.HashData(
                Encoding.UTF8.GetBytes($"{command.SourceProjectId:D}\n{name}")));
            result = await _idempotency.ExecuteAsync(userId, ProjectAction.Copy, key, fingerprint, async token =>
            {
                // The idempotency executor owns the transaction, including all imported sections.
                var source = command.SourceProjectId == Guid.Empty
                    ? null : await _repository.GetAsync(command.SourceProjectId, token);
                if (source is null) throw new ProjectNotFoundException(command.SourceProjectId);

                var configuration = _configuration ?? throw new DependencyUnavailableException();

                var copy = ScadaProject.Create(Guid.NewGuid(), name, userId, userId,
                    _timeProvider.GetUtcNow(), ProjectConfigChangeReason.Copied);
                await _repository.SaveAsync(copy, ProjectConfigVersions.NotStored, token);
                await _memberships.GrantCreatorAdministratorAsync(userId, copy.Id, token);
                await configuration.CopyAsync(source.Id, copy.Id, token);
                return new CopyProjectResult(copy.Id, copy.ConfigVersion);
            }, cancellationToken);
        }
        catch (Exception exception) when (exception is ProjectException
            or InvalidIdempotencyKeyException or IdempotencyConflictException or DependencyUnavailableException
            or ProjectTransferException)
        {
            var reason = exception switch
            {
                ProjectException projectError => projectError.Code,
                InvalidIdempotencyKeyException invalidKey => invalidKey.Code,
                IdempotencyConflictException conflict => conflict.Code,
                DependencyUnavailableException unavailable => unavailable.Code,
                ProjectTransferException transferError => transferError.Code,
                _ => throw new InvalidOperationException("Unexpected project rejection type.")
            };
            await AuditAsync(userId, command.SourceProjectId, "FAILED", reason, cancellationToken);
            throw;
        }

        await AuditAsync(userId, result.ProjectId, "SUCCEEDED", null, cancellationToken);
        return result;
    }

    private Task AuditAsync(string? userId, Guid resourceId, string outcome, string? reason,
        CancellationToken cancellationToken) =>
        _audit.WriteAsync(new ProjectAuditEvent(Guid.NewGuid(), _timeProvider.GetUtcNow(), userId,
            "project.copy", resourceId, outcome, reason, _correlation.CorrelationId), cancellationToken);
}

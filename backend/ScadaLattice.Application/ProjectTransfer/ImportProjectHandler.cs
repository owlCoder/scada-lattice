using System.Security.Cryptography;
using System.Text;
using ScadaLattice.Application.Abstractions;
using ScadaLattice.Application.AccessControl;
using ScadaLattice.Application.Exceptions;
using ScadaLattice.Application.Projects;
using ScadaLattice.Domain.Project;

namespace ScadaLattice.Application.ProjectTransfer;

/// <summary>
/// Creates a new project from an export file. The file is fully checked before the transaction starts;
/// the project, its sections and the idempotency result are committed together.
/// </summary>
public sealed class ImportProjectHandler
{
    public const int MaxContentBytes = 10 * 1024 * 1024;

    private readonly IProjectRepository _repository;
    private readonly ICurrentUser _currentUser;
    private readonly IProjectAuthorizationPort _authorization;
    private readonly IProjectAuditPort _audit;
    private readonly ICorrelationContext _correlation;
    private readonly TimeProvider _timeProvider;
    private readonly IProjectIdempotencyPort _idempotency;
    private readonly IProjectMembershipRepository? _memberships;
    private readonly ProjectTransferService _transfer;

    public ImportProjectHandler(
        IProjectRepository repository,
        ICurrentUser currentUser,
        IProjectAuthorizationPort authorization,
        IProjectAuditPort audit,
        ICorrelationContext correlation,
        TimeProvider timeProvider,
        IProjectIdempotencyPort idempotency,
        ProjectTransferService transfer,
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
        _transfer = transfer ?? throw new ArgumentNullException(nameof(transfer));
    }

    public async Task<ImportProjectResult> HandleAsync(
        ImportProjectCommand command,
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

        if (!await _authorization.IsAllowedAsync(userId, ProjectAction.Import, projectId: null, cancellationToken)
            || !await _authorization.IsAllowedAsync(userId, ProjectAction.Create, projectId: null, cancellationToken))
        {
            await WriteAuditAsync(userId, null, "DENIED", ForbiddenException.ErrorCode, cancellationToken);
            throw new ForbiddenException();
        }

        ImportProjectResult result;
        try
        {
            var key = IdempotencyKeyRules.Require(command.IdempotencyKey);
            var content = command.Content ?? Array.Empty<byte>();
            if (command.ContentTooLarge || content.Length > MaxContentBytes)
            {
                throw new ImportTooLargeException(MaxContentBytes);
            }

            var document = ProjectExportDocumentReader.Read(content);
            var name = ProjectNameRules.Normalize(command.Name ?? document.Source.Name);
            _transfer.Validate(document);

            var contentHash = Convert.ToHexString(SHA256.HashData(content));
            var fingerprint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{contentHash}\n{name}")));

            result = await _idempotency.ExecuteAsync(
                userId,
                ProjectAction.Import,
                key,
                fingerprint,
                token => CreateAndImportAsync(document, name, userId, token),
                cancellationToken);
        }
        catch (Exception exception) when (TryGetRejectionCode(exception, out var reason))
        {
            await WriteAuditAsync(userId, null, "FAILED", reason, cancellationToken);
            throw;
        }

        await WriteAuditAsync(userId, result.ProjectId, "SUCCEEDED", null, cancellationToken);
        return result;
    }

    private async Task<ImportProjectResult> CreateAndImportAsync(
        ProjectExportDocument document,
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
            origin: ProjectConfigChangeReason.Imported);

        await _repository.SaveAsync(project, ProjectConfigVersions.NotStored, cancellationToken);
        await _memberships.GrantCreatorAdministratorAsync(userId, project.Id, cancellationToken);
        await _transfer.ImportAsync(document, project.Id, cancellationToken);
        return new ImportProjectResult(project.Id, project.ConfigVersion);
    }

    private static bool TryGetRejectionCode(Exception exception, out string code)
    {
        code = exception switch
        {
            ProjectException projectError => projectError.Code,
            ProjectTransferException transferError => transferError.Code,
            ImportFormatException formatError => formatError.Code,
            ImportTooLargeException tooLarge => tooLarge.Code,
            InvalidIdempotencyKeyException invalidKey => invalidKey.Code,
            IdempotencyConflictException conflict => conflict.Code,
            _ => string.Empty
        };
        return code.Length > 0;
    }

    private Task WriteAuditAsync(
        string? actorId,
        Guid? resourceId,
        string outcome,
        string? reason,
        CancellationToken cancellationToken) =>
        _audit.WriteAsync(new ProjectAuditEvent(
            EventId: Guid.NewGuid(),
            OccurredAt: _timeProvider.GetUtcNow(),
            ActorId: actorId,
            Action: "project.import",
            ResourceId: resourceId,
            Outcome: outcome,
            Reason: reason,
            CorrelationId: _correlation.CorrelationId), cancellationToken);
}

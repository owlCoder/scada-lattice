using ScadaLattice.Application.Exceptions;
using ScadaLattice.Application.HMI.Interfaces;
using ScadaLattice.Domain.Audit;

namespace ScadaLattice.Application.HMI.Commands;

public sealed class SaveScreenDraftHandler
{
    private readonly IHmiRepository _repository;
    private readonly IHmiUnitOfWork _unitOfWork;
    private readonly IProjectAccessReader _accessReader;
    private readonly IHmiAuditPort _audit;
    private readonly TimeProvider _timeProvider;

    public SaveScreenDraftHandler(
        IHmiRepository repository,
        IHmiUnitOfWork unitOfWork,
        IProjectAccessReader accessReader,
        IHmiAuditPort audit,
        TimeProvider timeProvider)
    {
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
        _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
        _accessReader = accessReader ?? throw new ArgumentNullException(nameof(accessReader));
        _audit = audit ?? throw new ArgumentNullException(nameof(audit));
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
    }

    public async Task<SaveScreenDraftResult> HandleAsync(SaveScreenDraftCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        await HmiScreenUseCaseSupport.RequireRoleAsync(
            _accessReader, _audit, _timeProvider, command.ProjectId, command.ScreenId,
            command.ActorId, command.CorrelationId, "screen.save_draft",
            HmiScreenAccessPolicy.CanEdit, cancellationToken).ConfigureAwait(false);

        SaveScreenDraftResult result;
        int previousEditVersion = 0;
        try
        {
            result = await _unitOfWork.ExecuteInTransactionAsync(async token =>
            {
                var screen = await _repository
                    .GetScreenAsync(command.ProjectId, command.ScreenId, token)
                    .ConfigureAwait(false)
                    ?? throw new NotFoundException();

                previousEditVersion = screen.EditVersion;
                var draft = screen.SaveDraft(command.Definition, command.ExpectedEditVersion, command.ActorId, _timeProvider.GetUtcNow());
                await _repository
                    .UpdateScreenAsync(screen, command.ExpectedEditVersion, token)
                    .ConfigureAwait(false);

                return new SaveScreenDraftResult(screen.Id, screen.EditVersion, draft.VersionNumber);
            }, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (HmiScreenUseCaseSupport.IsAuditableFailure(exception))
        {
            var failure = HmiScreenUseCaseSupport.FailureDetails(exception);
            await HmiScreenUseCaseSupport.WriteAuditAsync(
                _audit, _timeProvider, command.ProjectId, failure.ResourceId ?? command.ScreenId,
                command.ActorId, command.CorrelationId, "screen.save_draft", AuditOutcome.Failed,
                failure.Reason, null, cancellationToken).ConfigureAwait(false);
            throw;
        }

        await HmiScreenUseCaseSupport.WriteAuditAsync(
            _audit, _timeProvider, command.ProjectId, result.ScreenId,
            command.ActorId, command.CorrelationId, "screen.save_draft", AuditOutcome.Succeeded,
            null,
            HmiScreenUseCaseSupport.EditVersionDetails(
                command.ProjectId, previousEditVersion, result.EditVersion),
            cancellationToken).ConfigureAwait(false);

        return result;
    }
}

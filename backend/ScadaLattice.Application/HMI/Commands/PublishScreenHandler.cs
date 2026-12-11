using ScadaLattice.Application.Exceptions;
using ScadaLattice.Application.HMI.Interfaces;
using ScadaLattice.Domain.Audit;

namespace ScadaLattice.Application.HMI.Commands;

public sealed class PublishScreenHandler
{
    private readonly IHmiRepository _repository;
    private readonly IHmiUnitOfWork _unitOfWork;
    private readonly IProjectAccessReader _accessReader;
    private readonly IHmiAuditPort _audit;
    private readonly HmiScreenBindingValidator _bindingValidator;
    private readonly TimeProvider _timeProvider;

    public PublishScreenHandler(
        IHmiRepository repository,
        IHmiUnitOfWork unitOfWork,
        IProjectAccessReader accessReader,
        IHmiAuditPort audit,
        HmiScreenBindingValidator bindingValidator,
        TimeProvider timeProvider)
    {
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
        _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
        _accessReader = accessReader ?? throw new ArgumentNullException(nameof(accessReader));
        _audit = audit ?? throw new ArgumentNullException(nameof(audit));
        _bindingValidator = bindingValidator ?? throw new ArgumentNullException(nameof(bindingValidator));
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
    }

    public async Task<PublishScreenResult> HandleAsync(PublishScreenCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        await HmiScreenUseCaseSupport.RequireRoleAsync(
            _accessReader, _audit, _timeProvider, command.ProjectId, command.ScreenId,
            command.ActorId, command.CorrelationId, "screen.publish",
            HmiScreenAccessPolicy.CanEdit, cancellationToken).ConfigureAwait(false);

        PublishScreenResult result;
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
                if (screen.Draft is { } draft)
                {
                    await _bindingValidator
                        .ValidateForPublishAsync(command.ProjectId, draft.Definition, token)
                        .ConfigureAwait(false);
                }

                var published = screen.Publish(command.ExpectedEditVersion, command.ActorId, _timeProvider.GetUtcNow());
                await _repository
                    .UpdateScreenAsync(screen, command.ExpectedEditVersion, token)
                    .ConfigureAwait(false);

                return new PublishScreenResult(screen.Id, screen.EditVersion, published.VersionNumber);
            }, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (HmiScreenUseCaseSupport.IsAuditableFailure(exception))
        {
            var failure = HmiScreenUseCaseSupport.FailureDetails(exception);
            await HmiScreenUseCaseSupport.WriteAuditAsync(
                _audit, _timeProvider, command.ProjectId, failure.ResourceId ?? command.ScreenId,
                command.ActorId, command.CorrelationId, "screen.publish", AuditOutcome.Failed,
                failure.Reason, null, cancellationToken).ConfigureAwait(false);
            throw;
        }

        await HmiScreenUseCaseSupport.WriteAuditAsync(
            _audit, _timeProvider, command.ProjectId, result.ScreenId,
            command.ActorId, command.CorrelationId, "screen.publish", AuditOutcome.Succeeded,
            null,
            HmiScreenUseCaseSupport.EditVersionDetails(
                command.ProjectId, previousEditVersion, result.EditVersion),
            cancellationToken).ConfigureAwait(false);

        return result;
    }
}

using ScadaLattice.Application.HMI.Interfaces;
using ScadaLattice.Domain.Audit;
using ScadaLattice.Domain.HMI;

namespace ScadaLattice.Application.HMI.Commands;

public sealed class CreateScreenHandler
{
    private readonly IHmiRepository _repository;
    private readonly IHmiUnitOfWork _unitOfWork;
    private readonly IProjectAccessReader _accessReader;
    private readonly IHmiAuditPort _audit;
    private readonly TimeProvider _timeProvider;

    public CreateScreenHandler(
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

    public async Task<CreateScreenResult> HandleAsync(CreateScreenCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        await HmiScreenUseCaseSupport.RequireRoleAsync(
            _accessReader, _audit, _timeProvider, command.ProjectId, command.ProjectId,
            command.ActorId, command.CorrelationId, "screen.create",
            HmiScreenAccessPolicy.CanEdit, cancellationToken).ConfigureAwait(false);

        CreateScreenResult result;
        try
        {
            result = await _unitOfWork.ExecuteInTransactionAsync(async token =>
            {
                var now = _timeProvider.GetUtcNow();
                var screen = HmiScreen.Create(
                    command.ProjectId,
                    command.Name,
                    command.Width,
                    command.Height,
                    command.ActorId,
                    now,
                    command.Description);
                var initialDefinition = new ScreenDefinition
                {
                    SchemaVersion = ScreenDefinitionValidator.SupportedSchemaVersion,
                    Elements = new List<ScreenElement>()
                };
                screen.SaveDraft(initialDefinition, screen.EditVersion, command.ActorId, now);

                await _repository.AddScreenAsync(screen, token).ConfigureAwait(false);
                return new CreateScreenResult(screen.Id, screen.EditVersion);
            }, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (HmiScreenUseCaseSupport.IsAuditableFailure(exception))
        {
            var failure = HmiScreenUseCaseSupport.FailureDetails(exception);
            await HmiScreenUseCaseSupport.WriteAuditAsync(
                _audit, _timeProvider, command.ProjectId, failure.ResourceId ?? command.ProjectId,
                command.ActorId, command.CorrelationId, "screen.create", AuditOutcome.Failed,
                failure.Reason, null, cancellationToken).ConfigureAwait(false);
            throw;
        }

        await HmiScreenUseCaseSupport.WriteAuditAsync(
            _audit, _timeProvider, command.ProjectId, result.ScreenId,
            command.ActorId, command.CorrelationId, "screen.create", AuditOutcome.Succeeded,
            null,
            HmiScreenUseCaseSupport.EditVersionDetails(command.ProjectId, 1, result.EditVersion),
            cancellationToken).ConfigureAwait(false);

        return result;
    }
}

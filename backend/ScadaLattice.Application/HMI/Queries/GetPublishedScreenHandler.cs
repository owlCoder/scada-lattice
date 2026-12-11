using ScadaLattice.Application.Exceptions;
using ScadaLattice.Application.HMI.Interfaces;

namespace ScadaLattice.Application.HMI.Queries;

public sealed class GetPublishedScreenHandler
{
    private readonly IHmiRepository _repository;
    private readonly IProjectAccessReader _accessReader;
    private readonly IHmiAuditPort _audit;
    private readonly TimeProvider _timeProvider;

    public GetPublishedScreenHandler(
        IHmiRepository repository,
        IProjectAccessReader accessReader,
        IHmiAuditPort audit,
        TimeProvider timeProvider)
    {
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
        _accessReader = accessReader ?? throw new ArgumentNullException(nameof(accessReader));
        _audit = audit ?? throw new ArgumentNullException(nameof(audit));
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
    }

    public async Task<GetPublishedScreenResult> HandleAsync(GetPublishedScreenQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        await HmiScreenUseCaseSupport.RequireRoleAsync(
            _accessReader, _audit, _timeProvider, query.ProjectId, query.ScreenId,
            query.ActorId, query.CorrelationId, "screen.read",
            HmiScreenAccessPolicy.CanReadPublished, cancellationToken).ConfigureAwait(false);

        var screen = await _repository
            .GetScreenAsync(query.ProjectId, query.ScreenId, cancellationToken)
            .ConfigureAwait(false)
            ?? throw new NotFoundException();
        var published = await _repository
            .GetPublishedVersionAsync(query.ProjectId, query.ScreenId, cancellationToken)
            .ConfigureAwait(false)
            ?? throw new NotFoundException();

        return new GetPublishedScreenResult(
            screen.Id,
            screen.ProjectId,
            screen.Name,
            screen.Description,
            screen.Width,
            screen.Height,
            screen.EditVersion,
            published.VersionNumber,
            published.SchemaVersion,
            published.CreatedBy,
            published.CreatedAt,
            published.PublishedBy,
            published.PublishedAt,
            ScreenDefinitionResultMapper.Map(published.Definition));
    }
}

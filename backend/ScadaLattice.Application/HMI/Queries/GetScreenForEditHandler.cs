using ScadaLattice.Application.Exceptions;
using ScadaLattice.Application.HMI.Interfaces;

namespace ScadaLattice.Application.HMI.Queries;

public sealed class GetScreenForEditHandler
{
    private readonly IHmiRepository _repository;
    private readonly IProjectAccessReader _accessReader;
    private readonly IHmiAuditPort _audit;
    private readonly TimeProvider _timeProvider;

    public GetScreenForEditHandler(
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

    public async Task<GetScreenForEditResult> HandleAsync(GetScreenForEditQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        await HmiScreenUseCaseSupport.RequireRoleAsync(
            _accessReader, _audit, _timeProvider, query.ProjectId, query.ScreenId,
            query.ActorId, query.CorrelationId, "screen.read",
            HmiScreenAccessPolicy.CanEdit, cancellationToken).ConfigureAwait(false);

        var screen = await _repository
            .GetScreenAsync(query.ProjectId, query.ScreenId, cancellationToken)
            .ConfigureAwait(false)
            ?? throw new NotFoundException();

        var version = screen.Draft;
        var source = "DRAFT";
        if (version is null)
        {
            version = screen.Published;
            source = "PUBLISHED";
        }

        if (version is null)
        {
            throw new NotFoundException();
        }

        return new GetScreenForEditResult(
            screen.Id,
            screen.ProjectId,
            screen.Name,
            screen.Description,
            screen.Width,
            screen.Height,
            screen.EditVersion,
            source,
            ScreenDefinitionResultMapper.Map(version.Definition));
    }
}

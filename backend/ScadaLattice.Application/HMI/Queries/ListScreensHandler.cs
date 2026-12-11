using ScadaLattice.Application.HMI.Interfaces;

namespace ScadaLattice.Application.HMI.Queries;

public sealed class ListScreensHandler
{
    private readonly IHmiRepository _repository;
    private readonly IProjectAccessReader _accessReader;
    private readonly IHmiAuditPort _audit;
    private readonly TimeProvider _timeProvider;

    public ListScreensHandler(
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

    public async Task<ListScreensResult> HandleAsync(
        ListScreensQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var role = await HmiScreenUseCaseSupport.RequireRoleAsync(
            _accessReader, _audit, _timeProvider, query.ProjectId, query.ProjectId,
            query.ActorId, query.CorrelationId, "screen.read",
            HmiScreenAccessPolicy.CanReadPublished, cancellationToken).ConfigureAwait(false);

        var screens = await _repository
            .ListByProjectAsync(query.ProjectId, cancellationToken)
            .ConfigureAwait(false);
        var visibleScreens = HmiScreenAccessPolicy.CanEdit(role)
            ? screens
            : screens.Where(screen => screen.Published is not null).ToArray();

        return new ListScreensResult(Array.AsReadOnly(visibleScreens.Select(screen =>
            new ScreenSummaryResult(
                screen.Id,
                screen.Name,
                screen.EditVersion,
                screen.Draft is not null,
                screen.Published is not null)).ToArray()));
    }
}

using ScadaLattice.Application.Abstractions;
using ScadaLattice.Application.Exceptions;
using ScadaLattice.Application.Projects;
using ScadaLattice.Domain.Audit;
using ScadaLattice.Domain.Project;

namespace ScadaLattice.Application.Audit;

/// <summary>
/// Searches the audit events of one project, only after checking that the caller can see that project.
/// </summary>
public sealed class SearchAuditEventsHandler
{
    private readonly IAuditEventRepository _repository;
    private readonly ICurrentUser _currentUser;
    private readonly IProjectAuthorizationPort _authorization;

    public SearchAuditEventsHandler(
        IAuditEventRepository repository,
        ICurrentUser currentUser,
        IProjectAuthorizationPort authorization)
    {
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
        _currentUser = currentUser ?? throw new ArgumentNullException(nameof(currentUser));
        _authorization = authorization ?? throw new ArgumentNullException(nameof(authorization));
    }

    /// <summary>
    /// Fails with <see cref="UnauthenticatedException"/> without a caller, <see cref="InvalidAuditQueryException"/>
    /// for an unusable query, and <see cref="ProjectNotFoundException"/> when the caller cannot see the project.
    /// </summary>
    public async Task<AuditEventPage> HandleAsync(
        AuditEventQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        cancellationToken.ThrowIfCancellationRequested();

        var userId = _currentUser.UserId;
        if (string.IsNullOrWhiteSpace(userId))
        {
            throw new UnauthenticatedException();
        }

        // Without a project filter the search would return events of every project, including other users' projects.
        if (query.ProjectId is not { } projectId)
        {
            throw new InvalidAuditQueryException("A project filter is required.");
        }

        query.Validate();

        // TODO (SC-12): the specification does not say which roles may read the audit.
        // Until that is decided, everyone who can read the project can read its audit events.
        var allowed = await _authorization.IsAllowedAsync(
            userId, ProjectAction.Read, projectId, cancellationToken);
        if (!allowed)
        {
            // Same answer as for a missing project, so the caller cannot learn that it exists.
            throw new ProjectNotFoundException(projectId);
        }

        return await _repository.QueryAsync(query, cancellationToken);
    }
}

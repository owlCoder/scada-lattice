using ScadaLattice.Application.Abstractions;
using ScadaLattice.Application.Exceptions;
using ScadaLattice.Application.Projects;
using ScadaLattice.Domain.Project;

namespace ScadaLattice.Application.Datasets;

/// <summary>
/// Access checks shared by the dataset operations (SC-11), the same as for simulators (SC-02): the caller must be
/// authenticated and must be able to see the project. A project the caller cannot see is reported as missing.
/// </summary>
/// <remarks>
/// Visibility (<see cref="ProjectAction.Read"/>) is the only project permission that exists today.
/// A separate permission for changing the configuration is expected from SC-12.
/// </remarks>
public sealed class DatasetAccess
{
    private readonly ICurrentUser _currentUser;
    private readonly IProjectAuthorizationPort _authorization;

    public DatasetAccess(ICurrentUser currentUser, IProjectAuthorizationPort authorization)
    {
        _currentUser = currentUser ?? throw new ArgumentNullException(nameof(currentUser));
        _authorization = authorization ?? throw new ArgumentNullException(nameof(authorization));
    }

    /// <summary>The authenticated user id, when that user can see the project.</summary>
    /// <exception cref="UnauthenticatedException">There is no authenticated caller.</exception>
    /// <exception cref="ProjectNotFoundException">The project id is empty or the caller cannot see the project.</exception>
    public async Task<string> RequireProjectAsync(Guid projectId, CancellationToken cancellationToken = default)
    {
        var userId = _currentUser.UserId;
        if (string.IsNullOrWhiteSpace(userId))
        {
            throw new UnauthenticatedException();
        }

        if (projectId == Guid.Empty
            || !await _authorization
                .IsAllowedAsync(userId, ProjectAction.Read, projectId, cancellationToken)
                .ConfigureAwait(false))
        {
            throw new ProjectNotFoundException(projectId);
        }

        return userId;
    }
}
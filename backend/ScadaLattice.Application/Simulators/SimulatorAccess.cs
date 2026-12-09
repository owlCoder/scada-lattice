using ScadaLattice.Application.Abstractions;
using ScadaLattice.Application.Exceptions;
using ScadaLattice.Application.Projects;
using ScadaLattice.Domain.Project;

namespace ScadaLattice.Application.Simulators;

/// <summary>
/// Access checks shared by the simulator operations (SC-02). The caller must be authenticated and must be
/// able to see the project. A project the caller cannot see is reported as missing, as SC-01 does.
/// </summary>
/// <remarks>
/// Visibility (<see cref="ProjectAction.Read"/>) is the only project permission that exists today.
/// A separate permission for changing the configuration is expected from SC-12.
/// </remarks>
public sealed class SimulatorAccess
{
    private readonly ICurrentUser _currentUser;
    private readonly IProjectAuthorizationPort _authorization;

    public SimulatorAccess(ICurrentUser currentUser, IProjectAuthorizationPort authorization)
    {
        _currentUser = currentUser;
        _authorization = authorization;
    }

    /// <summary>The authenticated user id.</summary>
    /// <exception cref="UnauthenticatedException">There is no authenticated caller.</exception>
    public string RequireUser()
    {
        var userId = _currentUser.UserId;
        if (string.IsNullOrWhiteSpace(userId))
        {
            throw new UnauthenticatedException();
        }

        return userId;
    }

    /// <summary>The authenticated user id, when that user can see the project.</summary>
    /// <exception cref="UnauthenticatedException">There is no authenticated caller.</exception>
    /// <exception cref="ProjectNotFoundException">The project id is empty or the caller cannot see the project.</exception>
    public async Task<string> RequireProjectAsync(Guid projectId, CancellationToken cancellationToken = default)
    {
        var userId = RequireUser();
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
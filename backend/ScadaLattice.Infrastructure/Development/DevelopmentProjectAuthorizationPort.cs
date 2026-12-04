using System.Collections.Concurrent;
using ScadaLattice.Application.Projects;

namespace ScadaLattice.Infrastructure.Development;

/// <summary>
/// Allow-all authorization stub for tests and local development while SC-12 is unavailable.
/// Must not be registered outside the Development environment in the application.
/// </summary>
public sealed class DevelopmentProjectAuthorizationPort : IProjectAuthorizationPort
{
    private readonly ConcurrentQueue<AuthorizationCall> _calls = new();

    /// <summary>Snapshot of calls recorded by this instance.</summary>
    public IReadOnlyList<AuthorizationCall> Calls => _calls.ToArray();

    public Task<bool> IsAllowedAsync(
        string userId,
        ProjectAction action,
        Guid? projectId,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _calls.Enqueue(new AuthorizationCall(userId, action, projectId));
        return Task.FromResult(true);
    }

    public sealed record AuthorizationCall(string UserId, ProjectAction Action, Guid? ProjectId);
}

using System.Collections.Concurrent;
using ScadaLattice.Application.Simulators.Lifecycle;

namespace ScadaLattice.Infrastructure.Development;

/// <summary>
/// Allow-all lifecycle authorization stub for tests and local development while the SC-12 adapter
/// is unavailable. Every caller is treated as an operator of every project.
/// Must not be registered outside the Development environment in the application; register it with
/// TryAdd so that a real SC-12 adapter registered earlier is kept.
/// </summary>
public sealed class DevelopmentLifecycleAuthorizationPort : ILifecycleAuthorizationPort
{
    private readonly ConcurrentQueue<AuthorizationCall> _calls = new();

    /// <summary>Snapshot of calls recorded by this instance.</summary>
    public IReadOnlyList<AuthorizationCall> Calls => _calls.ToArray();

    public Task<LifecycleAccess> CheckAsync(
        string userId,
        Guid projectId,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _calls.Enqueue(new AuthorizationCall(userId, projectId));
        return Task.FromResult(LifecycleAccess.Allowed);
    }

    public sealed record AuthorizationCall(string UserId, Guid ProjectId);
}

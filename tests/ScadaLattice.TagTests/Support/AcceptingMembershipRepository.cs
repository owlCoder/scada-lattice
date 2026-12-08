using System.Collections.Concurrent;
using ScadaLattice.Application.AccessControl;
using ScadaLattice.Domain.AccessControl;

namespace ScadaLattice.TagTests.Support;

/// <summary>
/// Membership double for tag transfer tests that use arbitrary user ids: every account exists and every write is recorded.
/// </summary>
internal sealed class AcceptingMembershipRepository : IProjectMembershipRepository
{
    private readonly ConcurrentDictionary<(string UserId, Guid ProjectId), RoleType> _roles = new();

    public IReadOnlyDictionary<(string UserId, Guid ProjectId), RoleType> Roles => _roles;

    public Task<RoleType?> GetRoleAsync(string userId, Guid projectId, CancellationToken cancellationToken = default) =>
        Task.FromResult(_roles.TryGetValue((userId, projectId), out var role) ? role : (RoleType?)null);

    public Task LockProjectAsync(Guid projectId, CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task<bool> AssignRoleAsync(ProjectMembership membership, CancellationToken cancellationToken = default)
    {
        _roles[(membership.UserId, membership.ProjectId)] = membership.Role;
        return Task.FromResult(true);
    }

    public Task RemoveAsync(string userId, Guid projectId, CancellationToken cancellationToken = default)
    {
        _roles.TryRemove((userId, projectId), out _);
        return Task.CompletedTask;
    }
}

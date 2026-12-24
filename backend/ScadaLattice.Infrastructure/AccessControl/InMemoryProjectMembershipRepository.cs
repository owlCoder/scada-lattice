using ScadaLattice.Application.AccessControl;
using ScadaLattice.Domain.AccessControl;
using ScadaLattice.Domain.Project;
using ScadaLattice.Infrastructure.ProjectRepository.InMemory;

namespace ScadaLattice.Infrastructure.AccessControl;

public sealed class InMemoryProjectMembershipRepository(InMemoryProjectStore store)
    : IProjectMembershipRepository, IInMemoryTransactionParticipant
{
    private HashSet<string> _users = new(StringComparer.Ordinal);
    private Dictionary<(string UserId, Guid ProjectId), RoleType> _roles = new();

    public Task<RoleType?> GetRoleAsync(string userId, Guid projectId, CancellationToken cancellationToken = default) =>
        store.ReadAsync<RoleType?>(_ => _roles.TryGetValue((userId, projectId), out var role) ? role : null,
            cancellationToken);

    // The in-memory unit of work already holds the project store's lock for the whole transaction.
    public Task LockProjectAsync(Guid projectId, CancellationToken cancellationToken = default) => Task.CompletedTask;

    public async Task<bool> AssignRoleAsync(ProjectMembership membership, CancellationToken cancellationToken = default)
    {
        var assigned = false;
        await store.MutateAsync(projects =>
        {
            if (!_users.Contains(membership.UserId))
            {
                return;
            }

            if (!projects.ContainsKey(membership.ProjectId))
            {
                throw new ProjectNotFoundException(membership.ProjectId);
            }

            _roles[(membership.UserId, membership.ProjectId)] = membership.Role;
            assigned = true;
        }, cancellationToken);
        return assigned;
    }

    public Task<IReadOnlyList<ProjectMembership>> ListAsync(Guid projectId, CancellationToken cancellationToken = default) =>
        store.ReadAsync<IReadOnlyList<ProjectMembership>>(_ => _roles
            .Where(entry => entry.Key.ProjectId == projectId)
            .OrderBy(entry => entry.Key.UserId, StringComparer.Ordinal)
            .Select(entry => new ProjectMembership(entry.Key.UserId, projectId, entry.Value))
            .ToList(), cancellationToken);

    public Task RemoveAsync(string userId, Guid projectId, CancellationToken cancellationToken = default) =>
        store.MutateAsync(_ => _roles.Remove((userId, projectId)), cancellationToken);

    internal Task AddUserAsync(User user, CancellationToken cancellationToken) =>
        store.MutateAsync(_ => _users.Add(user.Id), cancellationToken);

    object IInMemoryTransactionParticipant.Capture() =>
        new Snapshot(new(_users, StringComparer.Ordinal), new(_roles));

    void IInMemoryTransactionParticipant.Restore(object snapshot)
    {
        var saved = (Snapshot)snapshot;
        _users = saved.Users;
        _roles = saved.Roles;
    }

    private sealed record Snapshot(HashSet<string> Users, Dictionary<(string, Guid), RoleType> Roles);
}

using ScadaLattice.Domain.AccessControl;

namespace ScadaLattice.Application.AccessControl;

public interface IProjectMembershipRepository
{
    /// <summary>Returns null when the authenticated subject has no membership in this project.</summary>
    Task<RoleType?> GetRoleAsync(string userId, Guid projectId, CancellationToken cancellationToken = default);

    /// <summary>Serializes membership changes in the project until the current unit of work completes.</summary>
    Task LockProjectAsync(Guid projectId, CancellationToken cancellationToken = default);

    /// <summary>Inserts or updates the membership. Returns false when the target account does not exist.</summary>
    Task<bool> AssignRoleAsync(ProjectMembership membership, CancellationToken cancellationToken = default);

    /// <summary>Every membership of the project, ordered by user id.</summary>
    Task<IReadOnlyList<ProjectMembership>> ListAsync(Guid projectId, CancellationToken cancellationToken = default);

    /// <summary>Removes this membership if present.</summary>
    Task RemoveAsync(string userId, Guid projectId, CancellationToken cancellationToken = default);
}

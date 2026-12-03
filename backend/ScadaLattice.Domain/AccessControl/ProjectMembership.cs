using ScadaLattice.Domain.Project;

namespace ScadaLattice.Domain.AccessControl;

public sealed class ProjectMembership
{
    public ProjectMembership(string userId, Guid projectId, RoleType role)
    {
        UserId = ExternalUserIdRules.Normalize(userId);
        ProjectId = ProjectIds.Require(projectId);
        if (!Enum.IsDefined(role))
        {
            throw new InvalidProjectRoleException();
        }

        Role = role;
    }

    public string UserId { get; }
    public Guid ProjectId { get; }
    public RoleType Role { get; }
}

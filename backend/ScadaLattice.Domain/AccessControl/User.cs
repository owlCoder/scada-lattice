using ScadaLattice.Domain.Project;

namespace ScadaLattice.Domain.AccessControl;

/// <summary>Local reference to an authenticated subject. Roles belong to its project memberships.</summary>
public sealed class User
{
    public User(string id)
    {
        Id = ExternalUserIdRules.Normalize(id);
    }

    public string Id { get; }
}

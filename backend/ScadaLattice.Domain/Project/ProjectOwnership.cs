namespace ScadaLattice.Domain.Project;

/// <summary>
/// Owner of a project, stored as the SC-12 user id without any user-management behavior.
/// </summary>
public sealed class ProjectOwnership : IEquatable<ProjectOwnership>
{
    private ProjectOwnership(string userId) => UserId = userId;

    public string UserId { get; }

    public static ProjectOwnership From(string? userId) => new(ExternalUserIdRules.Normalize(userId));

    public bool Equals(ProjectOwnership? other) =>
        other is not null && string.Equals(UserId, other.UserId, StringComparison.Ordinal);

    public override bool Equals(object? obj) => obj is ProjectOwnership other && Equals(other);

    public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(UserId);

    public override string ToString() => UserId;
}

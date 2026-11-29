namespace ScadaLattice.Domain.Project;

/// <summary>
/// One recorded configuration version of a <see cref="ScadaProject"/>.
/// </summary>
public sealed class ProjectConfigVersion : IEquatable<ProjectConfigVersion>
{
    internal ProjectConfigVersion(
        int version,
        string changedBy,
        DateTimeOffset occurredAtUtc,
        ProjectConfigChangeReason reason)
    {
        if (version < ProjectConfigVersions.Initial)
        {
            throw new InvalidProjectStateException("Configuration version number must be at least 1.");
        }

        if (!Enum.IsDefined(reason))
        {
            throw new InvalidProjectStateException($"Unknown configuration change reason '{reason}'.");
        }

        Version = version;
        ChangedBy = ExternalUserIdRules.Normalize(changedBy);
        OccurredAt = UtcTimestamp.Require(occurredAtUtc, nameof(occurredAtUtc));
        Reason = reason;
    }

    public int Version { get; }

    /// <summary>SC-12 user id of the actor. Not interpreted by this module.</summary>
    public string ChangedBy { get; }

    public DateTimeOffset OccurredAt { get; }

    public ProjectConfigChangeReason Reason { get; }

    public bool Equals(ProjectConfigVersion? other) =>
        other is not null
        && Version == other.Version
        && string.Equals(ChangedBy, other.ChangedBy, StringComparison.Ordinal)
        && OccurredAt == other.OccurredAt
        && Reason == other.Reason;

    public override bool Equals(object? obj) => obj is ProjectConfigVersion other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(Version, ChangedBy, OccurredAt, Reason);
}

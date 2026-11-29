namespace ScadaLattice.Domain.Project;

/// <summary>
/// SCADA project identity, ownership, and configuration version (specification 4.1).
/// The aggregate does not know tags, screens, alarms, users, or transport.
/// </summary>
public sealed class ScadaProject
{
    private readonly List<ProjectConfigVersion> _versions = new();

    private ScadaProject(
        Guid id,
        string name,
        int configVersion,
        ProjectStatus status,
        ProjectOwnership ownership,
        DateTimeOffset createdAt,
        DateTimeOffset updatedAt)
    {
        Id = id;
        Name = name;
        ConfigVersion = configVersion;
        Status = status;
        Ownership = ownership;
        CreatedAt = createdAt;
        UpdatedAt = updatedAt;
    }

    public Guid Id { get; }

    public string Name { get; }

    public int ConfigVersion { get; private set; }

    public ProjectStatus Status { get; }

    public ProjectOwnership Ownership { get; }

    public DateTimeOffset CreatedAt { get; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public IReadOnlyList<ProjectConfigVersion> Versions => _versions.AsReadOnly();

    /// <summary>
    /// Opens a new project at configuration version 1.
    /// <paramref name="origin"/> is CREATED, IMPORTED, or COPIED. It is not a later edit.
    /// </summary>
    public static ScadaProject Create(
        Guid id,
        string name,
        string ownerId,
        string actorId,
        DateTimeOffset createdAtUtc,
        ProjectConfigChangeReason origin)
    {
        if (id == Guid.Empty)
        {
            throw new InvalidProjectStateException("Project id is required.");
        }

        if (origin is not (ProjectConfigChangeReason.Created
            or ProjectConfigChangeReason.Imported
            or ProjectConfigChangeReason.Copied))
        {
            throw new InvalidProjectStateException(
                "A new project starts as CREATED, IMPORTED, or COPIED. CONFIG_CHANGED only applies to a later edit.");
        }

        var createdAt = UtcTimestamp.Require(createdAtUtc, nameof(createdAtUtc));
        var project = new ScadaProject(
            id,
            ProjectNameRules.Normalize(name),
            ProjectConfigVersions.Initial,
            ProjectStatus.Active,
            ProjectOwnership.From(ownerId),
            createdAt,
            createdAt);

        project._versions.Add(new ProjectConfigVersion(
            ProjectConfigVersions.Initial,
            actorId,
            createdAt,
            origin));
        project.EnsureConsistent();
        return project;
    }

    /// <summary>
    /// Records a configuration change. The version grows by exactly one when
    /// <paramref name="expectedConfigVersion"/> is the current version; otherwise the aggregate is left unchanged.
    /// </summary>
    public void RecordConfigurationChange(int expectedConfigVersion, string changedBy, DateTimeOffset occurredAtUtc)
    {
        if (expectedConfigVersion != ConfigVersion)
        {
            throw new ProjectVersionConflictException(Id, expectedConfigVersion, ConfigVersion);
        }

        if (ConfigVersion == int.MaxValue)
        {
            throw new InvalidProjectStateException("Configuration version cannot increase past Int32.MaxValue.");
        }

        var occurredAt = UtcTimestamp.Require(occurredAtUtc, nameof(occurredAtUtc));
        if (occurredAt < UpdatedAt)
        {
            throw new InvalidProjectStateException("Configuration change timestamp cannot be earlier than the current update time.");
        }

        var nextVersion = ConfigVersion + 1;
        var entry = new ProjectConfigVersion(
            nextVersion,
            changedBy,
            occurredAt,
            ProjectConfigChangeReason.ConfigChanged);

        ConfigVersion = nextVersion;
        UpdatedAt = occurredAt;
        _versions.Add(entry);
        EnsureConsistent();
    }

    internal ScadaProject Copy() =>
        Restore(Id, Name, ConfigVersion, Status, Ownership.UserId, CreatedAt, UpdatedAt, _versions);

    internal static ScadaProject Restore(
        Guid id,
        string name,
        int configVersion,
        ProjectStatus status,
        string ownerId,
        DateTimeOffset createdAt,
        DateTimeOffset updatedAt,
        IEnumerable<ProjectConfigVersion> versions)
    {
        var project = new ScadaProject(
            id,
            name,
            configVersion,
            status,
            ProjectOwnership.From(ownerId),
            UtcTimestamp.Require(createdAt, nameof(createdAt)),
            UtcTimestamp.Require(updatedAt, nameof(updatedAt)));

        foreach (var version in versions)
        {
            project._versions.Add(new ProjectConfigVersion(
                version.Version,
                version.ChangedBy,
                version.OccurredAt,
                version.Reason));
        }

        project.EnsureConsistent();
        return project;
    }

    private void EnsureConsistent()
    {
        if (Id == Guid.Empty)
        {
            throw new InvalidProjectStateException("Project id is required.");
        }

        var normalizedName = ProjectNameRules.Normalize(Name);
        if (!string.Equals(normalizedName, Name, StringComparison.Ordinal))
        {
            throw new InvalidProjectStateException("Project name must already be trimmed and valid.");
        }

        if (!Enum.IsDefined(Status))
        {
            throw new InvalidProjectStateException($"Unknown project status '{Status}'.");
        }

        if (ConfigVersion < ProjectConfigVersions.Initial)
        {
            throw new InvalidProjectStateException("Configuration version must start at 1.");
        }

        if (UpdatedAt < CreatedAt)
        {
            throw new InvalidProjectStateException("Update time cannot be earlier than creation time.");
        }

        if (_versions.Count != ConfigVersion)
        {
            throw new InvalidProjectStateException(
                $"Project {Id} has config version {ConfigVersion} but {_versions.Count} history entries.");
        }

        for (var index = 0; index < _versions.Count; index++)
        {
            var entry = _versions[index];
            var expectedNumber = index + 1;
            if (entry.Version != expectedNumber)
            {
                throw new InvalidProjectStateException(
                    $"History of project {Id} must be contiguous from 1. Expected version {expectedNumber}, found {entry.Version}.");
            }

            var origin = index == 0;
            var reasonAllowed = origin
                ? entry.Reason is ProjectConfigChangeReason.Created
                    or ProjectConfigChangeReason.Imported
                    or ProjectConfigChangeReason.Copied
                : entry.Reason == ProjectConfigChangeReason.ConfigChanged;
            if (!reasonAllowed)
            {
                throw new InvalidProjectStateException(
                    $"History reason {entry.Reason} is not valid for configuration version {entry.Version}.");
            }
        }

        if (_versions[0].OccurredAt != CreatedAt)
        {
            throw new InvalidProjectStateException("Creation time must match the first configuration version.");
        }

        if (_versions[^1].OccurredAt != UpdatedAt)
        {
            throw new InvalidProjectStateException("Update time must match the latest configuration version.");
        }
    }
}

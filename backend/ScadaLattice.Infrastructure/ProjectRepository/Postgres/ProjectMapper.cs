namespace ScadaLattice.Infrastructure.ProjectRepository.Postgres;

using ScadaLattice.Domain.Project;

internal static class ProjectMapper
{
    public static ScadaProject ToDomain(ProjectRecord record)
    {
        var versions = record.Versions
            .OrderBy(version => version.Version)
            .Select(version => new ProjectConfigVersion(
                version.Version,
                version.ChangedBy,
                version.OccurredAt,
                ParseReason(version.Reason)))
            .ToList();

        return ScadaProject.Restore(
            record.Id,
            record.Name,
            record.ConfigVersion,
            ParseStatus(record.Status),
            record.OwnerId,
            record.CreatedAt,
            record.UpdatedAt,
            versions);
    }

    public static ProjectRecord ToNewRecord(ScadaProject project)
    {
        var record = new ProjectRecord
        {
            Id = project.Id,
            Name = project.Name,
            ConfigVersion = project.ConfigVersion,
            Status = ToStatusToken(project.Status),
            OwnerId = project.Ownership.UserId,
            CreatedAt = project.CreatedAt,
            UpdatedAt = project.UpdatedAt
        };

        foreach (var version in project.Versions)
        {
            record.Versions.Add(ToRecord(project.Id, version));
        }

        return record;
    }

    public static ProjectConfigVersionRecord ToRecord(Guid projectId, ProjectConfigVersion version) =>
        new()
        {
            ProjectId = projectId,
            Version = version.Version,
            ChangedBy = version.ChangedBy,
            OccurredAt = version.OccurredAt,
            Reason = ToReasonToken(version.Reason)
        };

    public static string ToStatusToken(ProjectStatus status) => status switch
    {
        ProjectStatus.Active => "Active",
        _ => throw new InvalidProjectStateException($"Unknown project status '{status}'.")
    };

    public static string ToReasonToken(ProjectConfigChangeReason reason) => reason switch
    {
        ProjectConfigChangeReason.Created => "CREATED",
        ProjectConfigChangeReason.Imported => "IMPORTED",
        ProjectConfigChangeReason.Copied => "COPIED",
        ProjectConfigChangeReason.ConfigChanged => "CONFIG_CHANGED",
        _ => throw new InvalidProjectStateException($"Unknown configuration change reason '{reason}'.")
    };

    private static ProjectStatus ParseStatus(string status) => status switch
    {
        "Active" => ProjectStatus.Active,
        _ => throw new InvalidOperationException($"Stored project status '{status}' is not recognized.")
    };

    private static ProjectConfigChangeReason ParseReason(string reason) => reason switch
    {
        "CREATED" => ProjectConfigChangeReason.Created,
        "IMPORTED" => ProjectConfigChangeReason.Imported,
        "COPIED" => ProjectConfigChangeReason.Copied,
        "CONFIG_CHANGED" => ProjectConfigChangeReason.ConfigChanged,
        _ => throw new InvalidOperationException($"Stored configuration change reason '{reason}' is not recognized.")
    };
}

using ScadaLattice.Domain.Project;
using ScadaLattice.Domain.Alarms.Enums;
using ScadaLattice.Domain.Alarms;

namespace ScadaLattice.Domain.Alarms.Models;

/// <summary>Project-scoped alarm configuration. Persistence and JSON encoding belong to an outer layer.</summary>
public sealed class AlarmRule
{
    public const int MaxNameLength = 150;
    public const int MaxDescriptionLength = 2000;

    private AlarmRule(
        Guid id,
        Guid projectId,
        Guid? instanceId,
        string name,
        string? description,
        AlarmCondition condition,
        AlarmSeverity severity,
        int priority,
        bool enabled,
        int version,
        DateTimeOffset createdAt,
        DateTimeOffset updatedAt)
    {
        Id = id;
        ProjectId = projectId;
        InstanceId = instanceId;
        Name = name;
        Description = description;
        Condition = condition;
        Severity = severity;
        Priority = priority;
        Enabled = enabled;
        Version = version;
        CreatedAt = createdAt;
        UpdatedAt = updatedAt;
    }

    public Guid Id { get; }

    public Guid ProjectId { get; }

    /// <summary>Optional instance scope. A null value means the rule is project-wide.</summary>
    public Guid? InstanceId { get; }

    public string Name { get; }

    public string? Description { get; }

    public AlarmCondition Condition { get; }

    public AlarmSeverity Severity { get; }

    public int Priority { get; }

    public bool Enabled { get; }

    /// <summary>Increments on every successful configuration change.</summary>
    public int Version { get; }

    public DateTimeOffset CreatedAt { get; }

    public DateTimeOffset UpdatedAt { get; }

    public static AlarmRule Create(
        Guid id,
        Guid projectId,
        Guid? instanceId,
        string? name,
        string? description,
        AlarmCondition condition,
        AlarmSeverity severity,
        int priority,
        DateTimeOffset createdAtUtc,
        bool enabled = true)
    {
        RequireId(id, nameof(id));
        RequireId(projectId, nameof(projectId));
        if (instanceId == Guid.Empty)
        {
            throw new InvalidAlarmRuleException("instanceId", "Instance id must be omitted or non-empty.");
        }

        ArgumentNullException.ThrowIfNull(condition);
        if (!Enum.IsDefined(severity))
        {
            throw new InvalidAlarmRuleException("severity", "Unknown alarm severity.");
        }

        var createdAt = UtcTimestamp.Require(createdAtUtc, nameof(createdAtUtc));
        return new AlarmRule(
            id,
            projectId,
            instanceId,
            NormalizeName(name),
            NormalizeDescription(description),
            condition,
            severity,
            priority,
            enabled,
            version: 1,
            createdAt,
            createdAt);
    }

    public AlarmRule Update(
        int expectedVersion,
        Guid? instanceId,
        string? name,
        string? description,
        AlarmCondition condition,
        AlarmSeverity severity,
        int priority,
        bool enabled,
        DateTimeOffset updatedAtUtc)
    {
        if (expectedVersion != Version)
        {
            throw new AlarmRuleVersionConflictException(Id, expectedVersion, Version);
        }

        if (Version == int.MaxValue)
        {
            throw new InvalidAlarmRuleException("version", "Alarm rule version cannot increase past Int32.MaxValue.");
        }

        ArgumentNullException.ThrowIfNull(condition);
        if (instanceId == Guid.Empty)
        {
            throw new InvalidAlarmRuleException("instanceId", "Instance id must be omitted or non-empty.");
        }
        if (!Enum.IsDefined(severity))
        {
            throw new InvalidAlarmRuleException("severity", "Unknown alarm severity.");
        }

        var updatedAt = UtcTimestamp.Require(updatedAtUtc, nameof(updatedAtUtc));
        if (updatedAt < UpdatedAt)
        {
            throw new InvalidAlarmRuleException("updatedAt", "Update time cannot be earlier than the previous update time.");
        }

        return new AlarmRule(
            Id,
            ProjectId,
            instanceId,
            NormalizeName(name),
            NormalizeDescription(description),
            condition,
            severity,
            priority,
            enabled,
            Version + 1,
            CreatedAt,
            updatedAt);
    }

    internal static AlarmRule Restore(
        Guid id,
        Guid projectId,
        Guid? instanceId,
        string name,
        string? description,
        AlarmCondition condition,
        AlarmSeverity severity,
        int priority,
        bool enabled,
        int version,
        DateTimeOffset createdAt,
        DateTimeOffset updatedAt)
    {
        var rule = new AlarmRule(
            id,
            projectId,
            instanceId,
            NormalizeName(name),
            NormalizeDescription(description),
            condition ?? throw new ArgumentNullException(nameof(condition)),
            severity,
            priority,
            enabled,
            version,
            UtcTimestamp.Require(createdAt, nameof(createdAt)),
            UtcTimestamp.Require(updatedAt, nameof(updatedAt)));

        if (id == Guid.Empty || projectId == Guid.Empty || instanceId == Guid.Empty || version < 1
            || !Enum.IsDefined(severity) || rule.UpdatedAt < rule.CreatedAt)
        {
            throw new InvalidAlarmRuleException("rule", "Stored alarm rule is inconsistent.");
        }

        return rule;
    }

    private static string NormalizeName(string? name)
    {
        var normalized = name?.Trim();
        if (string.IsNullOrWhiteSpace(normalized) || normalized.Length > MaxNameLength || normalized.Any(char.IsControl))
        {
            throw new InvalidAlarmRuleException("name", $"Name must contain 1 to {MaxNameLength} characters without control characters.");
        }

        return normalized;
    }

    private static string? NormalizeDescription(string? description)
    {
        if (description is null)
        {
            return null;
        }

        var normalized = description.Trim();
        if (normalized.Length > MaxDescriptionLength || normalized.Any(char.IsControl))
        {
            throw new InvalidAlarmRuleException("description", $"Description cannot exceed {MaxDescriptionLength} characters or contain control characters.");
        }

        return normalized.Length == 0 ? null : normalized;
    }

    private static void RequireId(Guid value, string field)
    {
        if (value == Guid.Empty)
        {
            throw new InvalidAlarmRuleException(field, "Identifier is required.");
        }
    }
}

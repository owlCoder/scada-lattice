namespace ScadaLattice.Infrastructure.AlarmRepository.Postgres;

/// <summary>EF persistence shape for one alarm activation and its captured context.</summary>
public sealed class AlarmOccurrenceRecord
{
    public Guid Id { get; set; }

    public Guid AlarmRuleId { get; set; }

    public Guid ProjectId { get; set; }

    public Guid? InstanceId { get; set; }

    public int RuleVersion { get; set; }

    public string ConditionSnapshotJson { get; set; } = string.Empty;

    public string State { get; set; } = string.Empty;

    public string Severity { get; set; } = string.Empty;

    public int Priority { get; set; }

    public DateTimeOffset ActivatedAt { get; set; }

    public DateTimeOffset? ClearedAt { get; set; }

    public DateTimeOffset? AcknowledgedAt { get; set; }

    public string? AcknowledgedByUserId { get; set; }

    public string TriggerContextJson { get; set; } = "[]";
}

using ScadaLattice.Domain.Alarms.Enums;
using ScadaLattice.Domain.Alarms.Models;
using ScadaLattice.Domain.Tags;

namespace ScadaLattice.Infrastructure.AlarmRepository.Postgres;

internal static class AlarmRecordMapper
{
    public static AlarmRuleRecord ToRecord(AlarmRule rule) => new()
    {
        Id = rule.Id,
        ProjectId = rule.ProjectId,
        InstanceId = rule.InstanceId,
        Name = rule.Name,
        Description = rule.Description,
        ConditionJson = AlarmJsonCodec.WriteCondition(rule.Condition),
        Severity = Write(rule.Severity),
        Priority = rule.Priority,
        Enabled = rule.Enabled,
        Version = rule.Version,
        CreatedAt = rule.CreatedAt,
        UpdatedAt = rule.UpdatedAt
    };

    public static AlarmRule ToDomain(AlarmRuleRecord record) => AlarmRule.Restore(
        record.Id,
        record.ProjectId,
        record.InstanceId,
        record.Name,
        record.Description,
        AlarmJsonCodec.ReadCondition(record.ConditionJson),
        ReadSeverity(record.Severity),
        record.Priority,
        record.Enabled,
        record.Version,
        record.CreatedAt,
        record.UpdatedAt);

    public static AlarmOccurrenceRecord ToRecord(AlarmOccurrence occurrence) => new()
    {
        Id = occurrence.Id,
        AlarmRuleId = occurrence.AlarmRuleId,
        ProjectId = occurrence.ProjectId,
        InstanceId = occurrence.InstanceId,
        RuleVersion = occurrence.RuleVersion,
        ConditionSnapshotJson = AlarmJsonCodec.WriteCondition(occurrence.ConditionSnapshot),
        State = Write(occurrence.State),
        Severity = Write(occurrence.Severity),
        Priority = occurrence.Priority,
        ActivatedAt = occurrence.ActivatedAt,
        ClearedAt = occurrence.ClearedAt,
        AcknowledgedAt = occurrence.AcknowledgedAt,
        AcknowledgedByUserId = occurrence.AcknowledgedByUserId,
        TriggerContextJson = AlarmJsonCodec.WriteTriggerContext(occurrence.TriggerContext)
    };

    public static AlarmOccurrence ToDomain(AlarmOccurrenceRecord record) => AlarmOccurrence.Restore(
        record.Id,
        record.AlarmRuleId,
        record.ProjectId,
        record.InstanceId,
        record.RuleVersion,
        AlarmJsonCodec.ReadCondition(record.ConditionSnapshotJson),
        ReadState(record.State),
        ReadSeverity(record.Severity),
        record.Priority,
        record.ActivatedAt,
        record.ClearedAt,
        record.AcknowledgedAt,
        record.AcknowledgedByUserId,
        AlarmJsonCodec.ReadTriggerContext(record.TriggerContextJson));

    public static string Write(AlarmSeverity severity) => severity.ToString().ToUpperInvariant();

    public static string Write(AlarmState state) => state switch
    {
        AlarmState.Normal => "NORMAL",
        AlarmState.ActiveUnack => "ACTIVE_UNACK",
        AlarmState.ActiveAck => "ACTIVE_ACK",
        AlarmState.ClearedUnack => "CLEARED_UNACK",
        AlarmState.ClearedAck => "CLEARED_ACK",
        _ => throw new InvalidOperationException($"Unknown alarm state '{state}'.")
    };

    private static AlarmSeverity ReadSeverity(string value) => Enum.TryParse<AlarmSeverity>(value, ignoreCase: true, out var severity)
        ? severity
        : throw new InvalidOperationException($"Unknown persisted alarm severity '{value}'.");

    private static AlarmState ReadState(string value) => value switch
    {
        "ACTIVE_UNACK" => AlarmState.ActiveUnack,
        "ACTIVE_ACK" => AlarmState.ActiveAck,
        "CLEARED_UNACK" => AlarmState.ClearedUnack,
        "CLEARED_ACK" => AlarmState.ClearedAck,
        _ => throw new InvalidOperationException($"Unknown persisted alarm state '{value}'.")
    };
}

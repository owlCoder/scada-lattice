using ScadaLattice.Domain.Project;
using ScadaLattice.Domain.Tags;
using ScadaLattice.Domain.Alarms.Enums;
using ScadaLattice.Domain.Alarms;

namespace ScadaLattice.Domain.Alarms.Models;

/// <summary>One alarm activation cycle. NORMAL means there is no occurrence and is not stored here.</summary>
public sealed class AlarmOccurrence
{
    private AlarmOccurrence(
        Guid id,
        Guid alarmRuleId,
        Guid projectId,
        Guid? instanceId,
        int ruleVersion,
        AlarmCondition conditionSnapshot,
        AlarmState state,
        AlarmSeverity severity,
        int priority,
        DateTimeOffset activatedAt,
        DateTimeOffset? clearedAt,
        DateTimeOffset? acknowledgedAt,
        string? acknowledgedByUserId,
        IReadOnlyList<AlarmTriggerSample> triggerContext)
    {
        Id = id;
        AlarmRuleId = alarmRuleId;
        ProjectId = projectId;
        InstanceId = instanceId;
        RuleVersion = ruleVersion;
        ConditionSnapshot = conditionSnapshot;
        State = state;
        Severity = severity;
        Priority = priority;
        ActivatedAt = activatedAt;
        ClearedAt = clearedAt;
        AcknowledgedAt = acknowledgedAt;
        AcknowledgedByUserId = acknowledgedByUserId;
        TriggerContext = triggerContext;
    }

    public Guid Id { get; }

    public Guid AlarmRuleId { get; }

    public Guid ProjectId { get; }

    /// <summary>Optional source instance for this activation. A rule may depend on multiple sources.</summary>
    public Guid? InstanceId { get; }

    public int RuleVersion { get; }

    public AlarmCondition ConditionSnapshot { get; }

    public AlarmState State { get; }

    public AlarmSeverity Severity { get; }

    public int Priority { get; }

    public DateTimeOffset ActivatedAt { get; }

    public DateTimeOffset? ClearedAt { get; }

    public DateTimeOffset? AcknowledgedAt { get; }

    /// <summary>Opaque authenticated subject id; it is not necessarily a GUID.</summary>
    public string? AcknowledgedByUserId { get; }

    /// <summary>Trigger readings captured when the alarm activated; simulation and UTC receipt times stay distinct.</summary>
    public IReadOnlyList<AlarmTriggerSample> TriggerContext { get; }

    public static AlarmOccurrence Activate(
        Guid id,
        AlarmRule rule,
        DateTimeOffset activatedAtUtc,
        IEnumerable<TagReading>? triggerContext = null,
        Guid? instanceId = null)
    {
        ArgumentNullException.ThrowIfNull(rule);
        if (id == Guid.Empty)
        {
            throw new InvalidAlarmRuleException("id", "Occurrence id is required.");
        }

        if (instanceId == Guid.Empty)
        {
            throw new InvalidAlarmRuleException("instanceId", "Instance id must be omitted or non-empty.");
        }

        if (rule.InstanceId is not null && instanceId != rule.InstanceId)
        {
            throw new InvalidAlarmRuleException("instanceId", "Occurrence instance must match the rule's instance scope.");
        }

        var readings = (triggerContext ?? Array.Empty<TagReading>()).Select(AlarmTriggerSample.FromReading).ToList();
        if (readings.Any(reading => reading.ProjectId != rule.ProjectId))
        {
            throw new InvalidAlarmRuleException("triggerContext", "Trigger readings must belong to the rule project.");
        }

        if (readings.Any(reading => !rule.Condition.ReferencedTagIds.Contains(reading.TagId)))
        {
            throw new InvalidAlarmRuleException("triggerContext", "Trigger readings must reference tags used by the rule condition.");
        }

        return new AlarmOccurrence(
            id,
            rule.Id,
            rule.ProjectId,
            instanceId,
            rule.Version,
            rule.Condition,
            AlarmState.ActiveUnack,
            rule.Severity,
            rule.Priority,
            UtcTimestamp.Require(activatedAtUtc, nameof(activatedAtUtc)),
            clearedAt: null,
            acknowledgedAt: null,
            acknowledgedByUserId: null,
            readings.AsReadOnly());
    }

    /// <summary>Acknowledgement and process recovery are independent transitions.</summary>
    public AlarmOccurrence Acknowledge(string userId, DateTimeOffset acknowledgedAtUtc)
    {
        var normalizedUserId = ExternalUserIdRules.Normalize(userId);
        if (State is not (AlarmState.ActiveUnack or AlarmState.ClearedUnack))
        {
            throw new InvalidAlarmTransitionException(Id, State, "acknowledge");
        }

        var acknowledgedAt = UtcTimestamp.Require(acknowledgedAtUtc, nameof(acknowledgedAtUtc));
        if (acknowledgedAt < ActivatedAt || (ClearedAt is not null && acknowledgedAt < ClearedAt))
        {
            throw new InvalidAlarmRuleException("acknowledgedAt", "Acknowledgement time cannot precede activation or clearing.");
        }

        return Copy(
            State == AlarmState.ActiveUnack ? AlarmState.ActiveAck : AlarmState.ClearedAck,
            ClearedAt,
            acknowledgedAt,
            normalizedUserId);
    }

    public AlarmOccurrence Clear(DateTimeOffset clearedAtUtc)
    {
        if (State is not (AlarmState.ActiveUnack or AlarmState.ActiveAck))
        {
            throw new InvalidAlarmTransitionException(Id, State, "clear");
        }

        var clearedAt = UtcTimestamp.Require(clearedAtUtc, nameof(clearedAtUtc));
        if (clearedAt < ActivatedAt || (AcknowledgedAt is not null && clearedAt < AcknowledgedAt))
        {
            throw new InvalidAlarmRuleException("clearedAt", "Clear time cannot precede activation or acknowledgement.");
        }

        return Copy(
            State == AlarmState.ActiveAck ? AlarmState.ClearedAck : AlarmState.ClearedUnack,
            clearedAt,
            AcknowledgedAt,
            AcknowledgedByUserId);
    }

    internal static AlarmOccurrence Restore(
        Guid id,
        Guid alarmRuleId,
        Guid projectId,
        Guid? instanceId,
        int ruleVersion,
        AlarmCondition conditionSnapshot,
        AlarmState state,
        AlarmSeverity severity,
        int priority,
        DateTimeOffset activatedAt,
        DateTimeOffset? clearedAt,
        DateTimeOffset? acknowledgedAt,
        string? acknowledgedByUserId,
        IReadOnlyList<AlarmTriggerSample> triggerContext)
    {
        if (id == Guid.Empty || alarmRuleId == Guid.Empty || projectId == Guid.Empty || instanceId == Guid.Empty
            || ruleVersion < 1 || !Enum.IsDefined(state) || state == AlarmState.Normal || !Enum.IsDefined(severity))
        {
            throw new InvalidAlarmRuleException("occurrence", "Stored alarm occurrence is inconsistent.");
        }

        var activated = UtcTimestamp.Require(activatedAt, nameof(activatedAt));
        DateTimeOffset? cleared = clearedAt is null ? null : UtcTimestamp.Require(clearedAt.Value, nameof(clearedAt));
        DateTimeOffset? acknowledged = acknowledgedAt is null ? null : UtcTimestamp.Require(acknowledgedAt.Value, nameof(acknowledgedAt));
        var isCleared = state is AlarmState.ClearedUnack or AlarmState.ClearedAck;
        var isAcknowledged = state is AlarmState.ActiveAck or AlarmState.ClearedAck;

        if (conditionSnapshot is null || triggerContext is null || isCleared != (cleared is not null)
            || isAcknowledged != (acknowledged is not null && acknowledgedByUserId is not null)
            || (!isAcknowledged && (acknowledged is not null || acknowledgedByUserId is not null))
            || (cleared is not null && cleared < activated)
            || (acknowledged is not null && acknowledged < activated)
            || triggerContext.Any(sample => sample.ProjectId != projectId
                || !conditionSnapshot.ReferencedTagIds.Contains(sample.TagId)))
        {
            throw new InvalidAlarmRuleException("occurrence", "Stored alarm occurrence state and timestamps disagree.");
        }

        return new AlarmOccurrence(
            id,
            alarmRuleId,
            projectId,
            instanceId,
            ruleVersion,
            conditionSnapshot,
            state,
            severity,
            priority,
            activated,
            cleared,
            acknowledged,
            acknowledgedByUserId is null ? null : ExternalUserIdRules.Normalize(acknowledgedByUserId),
            triggerContext.ToList().AsReadOnly());
    }

    private AlarmOccurrence Copy(
        AlarmState state,
        DateTimeOffset? clearedAt,
        DateTimeOffset? acknowledgedAt,
        string? acknowledgedByUserId) =>
        new(
            Id,
            AlarmRuleId,
            ProjectId,
            InstanceId,
            RuleVersion,
            ConditionSnapshot,
            state,
            Severity,
            Priority,
            ActivatedAt,
            clearedAt,
            acknowledgedAt,
            acknowledgedByUserId,
            TriggerContext);
}

/// <summary>Small immutable snapshot of a tag reading captured at activation time.</summary>
public sealed record AlarmTriggerSample(
    Guid ProjectId,
    Guid TagId,
    TagSourceKind SourceKind,
    Guid SourceId,
    TagValue? Value,
    TagQuality Quality,
    long Sequence,
    TimeSpan SimulatedAt,
    DateTimeOffset ReceivedAt)
{
    public static AlarmTriggerSample FromReading(TagReading reading)
    {
        ArgumentNullException.ThrowIfNull(reading);
        return new AlarmTriggerSample(
            reading.ProjectId,
            reading.TagId,
            reading.SourceKind,
            reading.SourceId,
            reading.Value,
            reading.Quality,
            reading.Sequence,
            reading.SimulatedAt,
            reading.ReceivedAt);
    }

    public static AlarmTriggerSample Create(
        Guid projectId,
        Guid tagId,
        TagSourceKind sourceKind,
        Guid sourceId,
        TagValue? value,
        TagQuality quality,
        long sequence,
        TimeSpan simulatedAt,
        DateTimeOffset receivedAtUtc)
    {
        if (projectId == Guid.Empty || tagId == Guid.Empty || sourceId == Guid.Empty
            || !Enum.IsDefined(sourceKind) || !Enum.IsDefined(quality) || sequence < 0 || simulatedAt < TimeSpan.Zero
            || (value is null && quality != TagQuality.Bad))
        {
            throw new InvalidAlarmRuleException("triggerContext", "Trigger sample is invalid.");
        }

        return new AlarmTriggerSample(
            projectId,
            tagId,
            sourceKind,
            sourceId,
            value,
            quality,
            sequence,
            simulatedAt,
            UtcTimestamp.Require(receivedAtUtc, nameof(receivedAtUtc)));
    }
}

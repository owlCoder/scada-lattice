namespace ScadaLattice.Domain.Alarms;

/// <summary>
/// One activation of an alarm rule (specification 4.1). Its state follows the alarm lifecycle (specification 4.2).
/// </summary>
public sealed class AlarmOccurrence
{
    public AlarmOccurrence(Guid id, Guid ruleId, AlarmState state, string? acknowledgedBy)
    {
        Id = id;
        RuleId = ruleId;
        State = state;
        AcknowledgedBy = acknowledgedBy;
    }

    public Guid Id { get; }

    public Guid RuleId { get; }

    public AlarmState State { get; }

    public string? AcknowledgedBy { get; }
}
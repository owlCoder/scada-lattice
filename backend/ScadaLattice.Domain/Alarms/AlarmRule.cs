namespace ScadaLattice.Domain.Alarms;

/// <summary>
/// Alarm rule (specification 4.1). Kept separate from each activation of the alarm.
/// </summary>
public sealed class AlarmRule
{
    public AlarmRule(Guid ruleId, AlarmCondition condition)
    {
        RuleId = ruleId;
        Condition = condition;
    }

    public Guid RuleId { get; }

    public AlarmCondition Condition { get; }
}
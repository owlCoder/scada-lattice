namespace ScadaLattice.Domain.Alarms;

public sealed class InvalidAlarmRuleException(string field, string message) : Exception(message)
{
    public string Field { get; } = field;
}

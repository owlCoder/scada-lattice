namespace ScadaLattice.Domain.Alarms;

public sealed class InvalidAlarmConditionException(string field, string message) : Exception(message)
{
    public string Field { get; } = field;
}

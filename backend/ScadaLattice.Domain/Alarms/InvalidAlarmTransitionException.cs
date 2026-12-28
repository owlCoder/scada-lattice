using ScadaLattice.Domain.Alarms.Enums;

namespace ScadaLattice.Domain.Alarms;

public sealed class InvalidAlarmTransitionException(Guid occurrenceId, AlarmState state, string action)
    : Exception($"Cannot {action} alarm occurrence {occurrenceId} while it is {state}.")
{
    public Guid OccurrenceId { get; } = occurrenceId;

    public AlarmState State { get; } = state;

    public string Action { get; } = action;
}

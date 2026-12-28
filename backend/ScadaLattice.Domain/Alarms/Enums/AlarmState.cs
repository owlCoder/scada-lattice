namespace ScadaLattice.Domain.Alarms.Enums;

/// <summary>Lifecycle state for an alarm activation.</summary>

public enum AlarmState
{
    Normal,
    ActiveUnack,
    ActiveAck,
    ClearedUnack,
    ClearedAck
}

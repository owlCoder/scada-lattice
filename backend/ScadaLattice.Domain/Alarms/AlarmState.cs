namespace ScadaLattice.Domain.Alarms;

/// <summary>
/// Alarm state (specification 4.2).
/// Acknowledgement does not mean the process is back in range (specification 4.3).
/// </summary>
public enum AlarmState
{
    Normal,
    ActiveUnack,
    ActiveAck,
    ClearedUnack,
    ClearedAck
}
namespace ScadaLattice.Domain.Alarms;

/// <summary>
/// When an alarm activates and clears: threshold, hysteresis and delay (specification SC-08, 6.1, 6.3).
/// </summary>
public sealed class AlarmCondition
{
    public AlarmCondition(double threshold, double hysteresis, TimeSpan delay)
    {
        Threshold = threshold;
        Hysteresis = hysteresis;
        Delay = delay;
    }

    public double Threshold { get; }

    public double Hysteresis { get; }

    public TimeSpan Delay { get; }
}
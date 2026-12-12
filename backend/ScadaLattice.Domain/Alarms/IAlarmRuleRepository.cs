namespace ScadaLattice.Domain.Alarms;

/// <summary>
/// Port for storing alarm rules (ARH-02, ARH-05).
/// </summary>
public interface IAlarmRuleRepository
{
    Task<IReadOnlyList<AlarmRule>> ListAsync(CancellationToken cancellationToken = default);
    Task SaveAsync(AlarmRule rule, CancellationToken cancellationToken = default);
}
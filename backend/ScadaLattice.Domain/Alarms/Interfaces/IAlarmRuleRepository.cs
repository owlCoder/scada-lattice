using ScadaLattice.Domain.Alarms.Models;

namespace ScadaLattice.Domain.Alarms.Interfaces;

/// <summary>Project-scoped persistence port for alarm configuration.</summary>
public interface IAlarmRuleRepository
{
    Task<AlarmRule?> GetAsync(Guid projectId, Guid ruleId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<AlarmRule>> ListAsync(Guid projectId, CancellationToken cancellationToken = default);

    Task AddAsync(AlarmRule rule, CancellationToken cancellationToken = default);

    /// <summary>Returns false without writing if the stored version differs from expectedVersion.</summary>
    Task<bool> UpdateAsync(
        AlarmRule rule,
        int expectedVersion,
        CancellationToken cancellationToken = default);
}

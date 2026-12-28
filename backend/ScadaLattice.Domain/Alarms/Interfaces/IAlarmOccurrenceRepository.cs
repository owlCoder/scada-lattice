using ScadaLattice.Domain.Alarms.Enums;
using ScadaLattice.Domain.Alarms.Models;

namespace ScadaLattice.Domain.Alarms.Interfaces;

/// <summary>Project-scoped persistence port for active and historical alarm activations.</summary>
public interface IAlarmOccurrenceRepository
{
    Task<AlarmOccurrence?> GetAsync(Guid projectId, Guid id, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<AlarmOccurrence>> ListAsync(Guid projectId, CancellationToken cancellationToken = default);

    Task AddAsync(AlarmOccurrence occurrence, CancellationToken cancellationToken = default);

    /// <summary>Returns false without writing if the stored state differs from expectedState.</summary>
    Task<bool> UpdateAsync(
        AlarmOccurrence occurrence,
        AlarmState expectedState,
        CancellationToken cancellationToken = default);
}

namespace ScadaLattice.Domain.Alarms;

/// <summary>
/// Port for storing alarm occurrences, active and historical (specification 4.1, chapter 8).
/// </summary>
public interface IAlarmOccurrenceRepository
{
    Task<AlarmOccurrence?> GetAsync(Guid id, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<AlarmOccurrence>> ListAsync(CancellationToken cancellationToken = default);

    Task AddAsync(AlarmOccurrence occurrence, CancellationToken cancellationToken = default);

    /// <summary>Writes nothing when the stored state differs from the expected one (specification 7).</summary>
    Task UpdateAsync(AlarmOccurrence occurrence, AlarmState expectedState, CancellationToken cancellationToken = default);
}
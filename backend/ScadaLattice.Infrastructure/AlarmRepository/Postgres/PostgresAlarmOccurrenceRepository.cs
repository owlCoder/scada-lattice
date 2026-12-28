using Microsoft.EntityFrameworkCore;
using ScadaLattice.Domain.Alarms.Enums;
using ScadaLattice.Domain.Alarms.Interfaces;
using ScadaLattice.Domain.Alarms.Models;

namespace ScadaLattice.Infrastructure.AlarmRepository.Postgres;

public sealed class PostgresAlarmOccurrenceRepository(IDbContextFactory<AlarmDbContext> contextFactory)
    : IAlarmOccurrenceRepository
{
    public async Task<AlarmOccurrence?> GetAsync(Guid projectId, Guid id, CancellationToken cancellationToken = default)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var record = await context.AlarmOccurrences
            .AsNoTracking()
            .SingleOrDefaultAsync(occurrence => occurrence.ProjectId == projectId && occurrence.Id == id, cancellationToken)
            .ConfigureAwait(false);
        return record is null ? null : AlarmRecordMapper.ToDomain(record);
    }

    public async Task<IReadOnlyList<AlarmOccurrence>> ListAsync(Guid projectId, CancellationToken cancellationToken = default)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var records = await context.AlarmOccurrences
            .AsNoTracking()
            .Where(occurrence => occurrence.ProjectId == projectId)
            .OrderByDescending(occurrence => occurrence.ActivatedAt)
            .ThenBy(occurrence => occurrence.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return records.Select(AlarmRecordMapper.ToDomain).ToList().AsReadOnly();
    }

    public async Task AddAsync(AlarmOccurrence occurrence, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(occurrence);
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        context.AlarmOccurrences.Add(AlarmRecordMapper.ToRecord(occurrence));
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<bool> UpdateAsync(
        AlarmOccurrence occurrence,
        AlarmState expectedState,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(occurrence);
        if (expectedState == AlarmState.Normal || !Enum.IsDefined(expectedState))
        {
            throw new ArgumentOutOfRangeException(nameof(expectedState), "An occurrence can only transition from an active or cleared state.");
        }

        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var updated = await context.AlarmOccurrences
            .Where(stored => stored.ProjectId == occurrence.ProjectId
                && stored.Id == occurrence.Id
                && stored.State == AlarmRecordMapper.Write(expectedState))
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(stored => stored.State, AlarmRecordMapper.Write(occurrence.State))
                .SetProperty(stored => stored.ClearedAt, occurrence.ClearedAt)
                .SetProperty(stored => stored.AcknowledgedAt, occurrence.AcknowledgedAt)
                .SetProperty(stored => stored.AcknowledgedByUserId, occurrence.AcknowledgedByUserId),
                cancellationToken)
            .ConfigureAwait(false);
        return updated == 1;
    }
}

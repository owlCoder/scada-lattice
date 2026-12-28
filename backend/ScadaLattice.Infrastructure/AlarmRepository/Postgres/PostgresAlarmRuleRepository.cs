using Microsoft.EntityFrameworkCore;
using ScadaLattice.Domain.Alarms.Interfaces;
using ScadaLattice.Domain.Alarms.Models;

namespace ScadaLattice.Infrastructure.AlarmRepository.Postgres;

public sealed class PostgresAlarmRuleRepository(IDbContextFactory<AlarmDbContext> contextFactory) : IAlarmRuleRepository
{
    public async Task<AlarmRule?> GetAsync(Guid projectId, Guid ruleId, CancellationToken cancellationToken = default)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var record = await context.AlarmRules
            .AsNoTracking()
            .SingleOrDefaultAsync(rule => rule.ProjectId == projectId && rule.Id == ruleId, cancellationToken)
            .ConfigureAwait(false);
        return record is null ? null : AlarmRecordMapper.ToDomain(record);
    }

    public async Task<IReadOnlyList<AlarmRule>> ListAsync(Guid projectId, CancellationToken cancellationToken = default)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var records = await context.AlarmRules
            .AsNoTracking()
            .Where(rule => rule.ProjectId == projectId)
            .OrderBy(rule => rule.Name)
            .ThenBy(rule => rule.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return records.Select(AlarmRecordMapper.ToDomain).ToList().AsReadOnly();
    }

    public async Task AddAsync(AlarmRule rule, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(rule);
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        context.AlarmRules.Add(AlarmRecordMapper.ToRecord(rule));
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<bool> UpdateAsync(
        AlarmRule rule,
        int expectedVersion,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(rule);
        if (rule.Version != expectedVersion + 1)
        {
            throw new ArgumentException("Updated rule version must be exactly expectedVersion + 1.", nameof(rule));
        }

        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var updated = await context.AlarmRules
            .Where(stored => stored.ProjectId == rule.ProjectId && stored.Id == rule.Id && stored.Version == expectedVersion)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(stored => stored.InstanceId, rule.InstanceId)
                .SetProperty(stored => stored.Name, rule.Name)
                .SetProperty(stored => stored.Description, rule.Description)
                .SetProperty(stored => stored.ConditionJson, AlarmJsonCodec.WriteCondition(rule.Condition))
                .SetProperty(stored => stored.Severity, AlarmRecordMapper.Write(rule.Severity))
                .SetProperty(stored => stored.Priority, rule.Priority)
                .SetProperty(stored => stored.Enabled, rule.Enabled)
                .SetProperty(stored => stored.Version, rule.Version)
                .SetProperty(stored => stored.UpdatedAt, rule.UpdatedAt),
                cancellationToken)
            .ConfigureAwait(false);
        return updated == 1;
    }
}

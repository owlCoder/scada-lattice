using System.Data;
using Microsoft.EntityFrameworkCore;
using ScadaLattice.Domain.Tags;
using ScadaLattice.Domain.Tags.Quality;
using ScadaLattice.Infrastructure.TagRegistry.Postgres;

namespace ScadaLattice.Infrastructure.CurrentTagValues.Postgres;

/// <summary>
/// PostgreSQL current values. Each call uses its own short-lived context, so one instance can be shared and called
/// concurrently. Telemetry is not a configuration change, so it does not use the project transaction.
/// </summary>
public sealed class PostgresCurrentTagValueStore : ICurrentTagValueStore
{
    private readonly IDbContextFactory<TagDbContext> _contexts;

    public PostgresCurrentTagValueStore(IDbContextFactory<TagDbContext> contexts)
    {
        _contexts = contexts ?? throw new ArgumentNullException(nameof(contexts));
    }

    public async Task<CurrentTagValue?> GetAsync(
        Guid projectId,
        Guid tagId,
        CancellationToken cancellationToken = default)
    {
        await using var context = await _contexts.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var record = await context.CurrentValues.AsNoTracking()
            .Include(row => row.Tag)
            .SingleOrDefaultAsync(row => row.TagId == tagId && row.Tag.ProjectId == projectId, cancellationToken)
            .ConfigureAwait(false);
        return record is null ? null : TagCurrentValueMapper.ToDomain(record, record.Tag);
    }

    public async Task<IReadOnlyList<CurrentTagValue>> ListAsync(CancellationToken cancellationToken = default)
    {
        await using var context = await _contexts.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var records = await context.CurrentValues.AsNoTracking()
            .Include(row => row.Tag)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return records.Select(record => TagCurrentValueMapper.ToDomain(record, record.Tag)).ToList().AsReadOnly();
    }

    /// <inheritdoc />
    /// <exception cref="TagNotFoundException">The tag was removed after intake accepted the reading.</exception>
    public async Task<ReadingOrderOutcome> ApplyAsync(TagReading reading, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(reading);

        await using var context = await _contexts.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await context.Database
            .BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken)
            .ConfigureAwait(false);

        // The tag row exists even before the first reading, so its lock puts all readings of one tag in order.
        var tags = await context.Tags
            .FromSql($"SELECT * FROM tags WHERE id = {reading.TagId} AND project_id = {reading.ProjectId} FOR NO KEY UPDATE")
            .AsNoTracking()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var tag = tags.SingleOrDefault() ?? throw new TagNotFoundException(reading.ProjectId, reading.TagId);

        // This lock keeps MarkStaleAsync out until the new value is stored.
        var records = await context.CurrentValues
            .FromSql($"SELECT * FROM tag_current_values WHERE tag_id = {reading.TagId} FOR UPDATE")
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var record = records.SingleOrDefault();
        var current = record is null ? null : TagCurrentValueMapper.ToDomain(record, tag);

        var outcome = ReadingOrderRule.Decide(current?.Reading, reading);
        if (outcome != ReadingOrderOutcome.Current)
        {
            return outcome;
        }

        if (record is null)
        {
            record = new TagCurrentValueRecord();
            context.CurrentValues.Add(record);
        }

        var next = current is not null && StaleRule.IsFrozen(current.Reading, reading)
            ? current.Repeat(reading)
            : CurrentTagValue.Of(reading, current);
        TagCurrentValueMapper.Write(next, record);
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        return outcome;
    }

    public async Task MarkStaleAsync(
        Guid projectId,
        Guid tagId,
        DateTimeOffset expectedMeasuredAt,
        CancellationToken cancellationToken = default)
    {
        var expected = expectedMeasuredAt.ToUniversalTime();
        var stale = TagTokens.ToToken(TagQuality.Stale);

        // One conditional UPDATE: a measurement stored in the meantime no longer matches and stays as it is.
        await using var context = await _contexts.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await context.CurrentValues
            .Where(row => row.TagId == tagId && row.Tag.ProjectId == projectId && row.MeasuredAt == expected)
            .ExecuteUpdateAsync(setters => setters.SetProperty(row => row.Quality, stale), cancellationToken)
            .ConfigureAwait(false);
    }
}

using Microsoft.EntityFrameworkCore;
using Npgsql;
using ScadaLattice.Domain.Audit;

namespace ScadaLattice.Infrastructure.AuditRepository.Postgres;

/// <summary>
/// PostgreSQL audit store. Each call uses its own short-lived context, so one instance can be shared and
/// called concurrently. Only appends and reads exist: there is no update or delete.
/// </summary>
public sealed class PostgresAuditEventRepository : IAuditEventRepository
{
    private readonly IDbContextFactory<AuditDbContext> _contextFactory;

    public PostgresAuditEventRepository(IDbContextFactory<AuditDbContext> contextFactory)
    {
        _contextFactory = contextFactory;
    }

    public async Task AppendAsync(AuditEvent auditEvent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(auditEvent);

        await using var context = await _contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        context.Audit.Add(AuditMapper.ToRecord(auditEvent));
        try
        {
            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new DuplicateAuditEventException(auditEvent.Id);
        }
    }

    public async Task<AuditEventPage> QueryAsync(AuditEventQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        query.Validate();

        await using var context = await _contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        IQueryable<AuditRecord> rows = context.Audit.AsNoTracking();

        if (query.ProjectId is { } projectId)
        {
            rows = rows.Where(row => row.ProjectId == projectId);
        }

        if (query.Category is { } category)
        {
            var categoryText = AuditMapper.ToText(category);
            rows = rows.Where(row => row.Category == categoryText);
        }

        if (query.ActorId is { } actorId)
        {
            rows = rows.Where(row => row.ActorId == actorId);
        }

        if (query.InstanceId is { } instanceId)
        {
            rows = rows.Where(row => row.InstanceId == instanceId);
        }

        if (query.From is { } from)
        {
            var fromUtc = from.ToUniversalTime();
            rows = rows.Where(row => row.OccurredAt >= fromUtc);
        }

        if (query.To is { } to)
        {
            var toUtc = to.ToUniversalTime();
            rows = rows.Where(row => row.OccurredAt < toUtc);
        }

        if (query.CorrelationId is { } correlationId)
        {
            rows = rows.Where(row => row.CorrelationId == correlationId);
        }

        var totalCount = await rows.CountAsync(cancellationToken).ConfigureAwait(false);

        var ordered = query.NewestFirst
            ? rows.OrderByDescending(row => row.OccurredAt).ThenByDescending(row => row.Id)
            : rows.OrderBy(row => row.OccurredAt).ThenBy(row => row.Id);

        var page = await ordered
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return new AuditEventPage(page.Select(AuditMapper.ToDomain).ToList(), totalCount, query.Page, query.PageSize);
    }
}

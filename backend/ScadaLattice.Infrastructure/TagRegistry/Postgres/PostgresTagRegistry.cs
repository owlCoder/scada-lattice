using Microsoft.EntityFrameworkCore;
using Npgsql;
using ScadaLattice.Domain.Tags;
using ScadaLattice.Infrastructure.ProjectRepository.Postgres;

namespace ScadaLattice.Infrastructure.TagRegistry.Postgres;

/// <summary>
/// PostgreSQL tag registry. Every operation uses the connection and the current transaction of the project module,
/// so tags and the project configuration are committed or rolled back together. Scoped, like <c>ProjectDbContext</c>.
/// </summary>
public sealed class PostgresTagRegistry : ITagRegistry
{
    private readonly ProjectDbTransactionAccessor _project;

    public PostgresTagRegistry(ProjectDbTransactionAccessor project)
    {
        _project = project ?? throw new ArgumentNullException(nameof(project));
    }

    public async Task<TagDefinition?> GetAsync(
        Guid projectId,
        Guid tagId,
        CancellationToken cancellationToken = default)
    {
        TagRegistryRules.RequireId(projectId, "projectId");
        TagRegistryRules.RequireId(tagId, "tagId");

        await using var context = await OpenAsync(cancellationToken).ConfigureAwait(false);
        var record = await context.Tags.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == tagId && row.ProjectId == projectId, cancellationToken)
            .ConfigureAwait(false);
        return record is null ? null : TagMapper.ToDomain(record);
    }

    public async Task<TagDefinition?> FindAsync(
        Guid projectId,
        Guid sourceId,
        string key,
        CancellationToken cancellationToken = default)
    {
        TagRegistryRules.RequireId(projectId, "projectId");
        TagRegistryRules.RequireId(sourceId, "sourceId");
        var requiredKey = TagKeyRules.Require(key);

        await using var context = await OpenAsync(cancellationToken).ConfigureAwait(false);
        var record = await context.Tags.AsNoTracking()
            .SingleOrDefaultAsync(
                row => row.ProjectId == projectId && row.SourceId == sourceId && row.Key == requiredKey,
                cancellationToken)
            .ConfigureAwait(false);
        return record is null ? null : TagMapper.ToDomain(record);
    }

    public async Task<IReadOnlyList<TagDefinition>> ListAsync(
        Guid projectId,
        Guid? sourceId = null,
        CancellationToken cancellationToken = default)
    {
        TagRegistryRules.RequireId(projectId, "projectId");
        if (sourceId is not null)
        {
            TagRegistryRules.RequireId(sourceId.Value, "sourceId");
        }

        await using var context = await OpenAsync(cancellationToken).ConfigureAwait(false);
        var records = await context.Tags.AsNoTracking()
            .Where(row => row.ProjectId == projectId && (sourceId == null || row.SourceId == sourceId))
            .OrderBy(row => row.SourceId)
            .ThenBy(row => row.Key)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return records.Select(TagMapper.ToDomain).ToList().AsReadOnly();
    }

    public async Task AddAsync(IReadOnlyCollection<TagDefinition> tags, CancellationToken cancellationToken = default)
    {
        TagRegistryRules.EnsureBatch(tags);
        cancellationToken.ThrowIfCancellationRequested();
        if (tags.Count == 0)
        {
            return;
        }

        await using var context = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await EnsureNoClashAsync(context, tags, cancellationToken).ConfigureAwait(false);
        context.Tags.AddRange(tags.Select(TagMapper.ToRecord));
        try
        {
            // One SaveChanges writes all rows or none. Inside a project transaction it uses a savepoint.
            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException exception)
            when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Another transaction stored the same id or key after the check. The check now sees it and names the tag.
            await EnsureNoClashAsync(context, tags, cancellationToken).ConfigureAwait(false);
            throw;
        }
    }

    public async Task<int> RemoveSourceAsync(
        Guid projectId,
        Guid sourceId,
        CancellationToken cancellationToken = default)
    {
        TagRegistryRules.RequireId(projectId, "projectId");
        TagRegistryRules.RequireId(sourceId, "sourceId");

        await using var context = await OpenAsync(cancellationToken).ConfigureAwait(false);
        return await context.Tags
            .Where(row => row.ProjectId == projectId && row.SourceId == sourceId)
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>The same checks, in the same order, as the in-memory registry.</summary>
    private static async Task EnsureNoClashAsync(
        TagDbContext context,
        IReadOnlyCollection<TagDefinition> tags,
        CancellationToken cancellationToken)
    {
        var ids = tags.Select(tag => tag.Id).ToArray();
        var projectIds = tags.Select(tag => tag.ProjectId).Distinct().ToArray();
        var sourceIds = tags.Select(tag => tag.SourceId).Distinct().ToArray();

        var stored = await context.Tags.AsNoTracking()
            .Where(row => ids.Contains(row.Id)
                || (projectIds.Contains(row.ProjectId) && sourceIds.Contains(row.SourceId)))
            .Select(row => new { row.Id, row.ProjectId, row.SourceId, row.Key, row.SourceKind })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var storedIds = stored.Select(row => row.Id).ToHashSet();
        var storedKeys = stored.Select(row => (row.ProjectId, row.SourceId, row.Key)).ToHashSet();
        var storedKinds = new Dictionary<(Guid ProjectId, Guid SourceId), string>();
        foreach (var row in stored)
        {
            storedKinds.TryAdd((row.ProjectId, row.SourceId), row.SourceKind);
        }

        foreach (var tag in tags)
        {
            if (storedIds.Contains(tag.Id))
            {
                throw new DuplicateTagException(tag.Id);
            }

            if (storedKeys.Contains((tag.ProjectId, tag.SourceId, tag.Key)))
            {
                throw new DuplicateTagException(tag.ProjectId, tag.SourceId, tag.Key);
            }

            if (storedKinds.TryGetValue((tag.ProjectId, tag.SourceId), out var kind))
            {
                TagRegistryRules.EnsureSourceKind(TagMapper.ToSourceKind(kind), tag);
            }
        }
    }

    private async Task<TagDbContext> OpenAsync(CancellationToken cancellationToken)
    {
        var context = TagDbContext.On(_project.Connection);
        try
        {
            if (_project.CurrentTransaction is { } transaction)
            {
                await context.Database.UseTransactionAsync(transaction, cancellationToken).ConfigureAwait(false);
            }

            return context;
        }
        catch
        {
            await context.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }
}

using ScadaLattice.Domain.Tags;

namespace ScadaLattice.Infrastructure.TagRegistry.InMemory;

public sealed class InMemoryTagRegistry : ITagRegistry
{
    private readonly InMemoryTagStore _store;

    public InMemoryTagRegistry(InMemoryTagStore store)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
    }

    public Task<TagDefinition?> GetAsync(Guid projectId, Guid tagId, CancellationToken cancellationToken = default)
    {
        TagRegistryRules.RequireId(projectId, "projectId");
        TagRegistryRules.RequireId(tagId, "tagId");
        cancellationToken.ThrowIfCancellationRequested();
        var tag = _store.Execute(tables =>
            tables.ById.TryGetValue(tagId, out var found) && found.ProjectId == projectId ? found : null);
        return Task.FromResult(tag);
    }

    public Task<TagDefinition?> FindAsync(
        Guid projectId,
        Guid sourceId,
        string key,
        CancellationToken cancellationToken = default)
    {
        TagRegistryRules.RequireId(projectId, "projectId");
        TagRegistryRules.RequireId(sourceId, "sourceId");
        var normalizedKey = TagKeyRules.Require(key);
        cancellationToken.ThrowIfCancellationRequested();
        var tag = _store.Execute(tables =>
            tables.ByKey.TryGetValue(new TagNaturalKey(projectId, sourceId, normalizedKey), out var id)
                ? tables.ById[id]
                : null);
        return Task.FromResult(tag);
    }

    public Task<IReadOnlyList<TagDefinition>> ListAsync(
        Guid projectId,
        Guid? sourceId = null,
        CancellationToken cancellationToken = default)
    {
        TagRegistryRules.RequireId(projectId, "projectId");
        if (sourceId is not null)
        {
            TagRegistryRules.RequireId(sourceId.Value, "sourceId");
        }

        cancellationToken.ThrowIfCancellationRequested();
        var tags = _store.Execute(tables => (IReadOnlyList<TagDefinition>)tables.ById.Values
            .Where(tag => tag.ProjectId == projectId && (sourceId is null || tag.SourceId == sourceId.Value))
            .OrderBy(tag => tag.SourceId)
            .ThenBy(tag => tag.Key, StringComparer.Ordinal)
            .ToList()
            .AsReadOnly());
        return Task.FromResult(tags);
    }

    public Task AddAsync(IReadOnlyCollection<TagDefinition> tags, CancellationToken cancellationToken = default)
    {
        TagRegistryRules.EnsureBatch(tags);
        cancellationToken.ThrowIfCancellationRequested();
        if (tags.Count == 0)
        {
            return Task.CompletedTask;
        }

        _store.Execute(tables =>
        {
            var storedKinds = new Dictionary<(Guid ProjectId, Guid SourceId), TagSourceKind>();
            foreach (var stored in tables.ById.Values)
            {
                storedKinds.TryAdd((stored.ProjectId, stored.SourceId), stored.SourceKind);
            }

            // Every check runs before the first write, so a failed batch leaves the store unchanged.
            foreach (var tag in tags)
            {
                if (tables.ById.ContainsKey(tag.Id))
                {
                    throw new DuplicateTagException(tag.Id);
                }

                if (tables.ByKey.ContainsKey(NaturalKey(tag)))
                {
                    throw new DuplicateTagException(tag.ProjectId, tag.SourceId, tag.Key);
                }

                if (storedKinds.TryGetValue((tag.ProjectId, tag.SourceId), out var kind))
                {
                    TagRegistryRules.EnsureSourceKind(kind, tag);
                }
            }

            foreach (var tag in tags)
            {
                tables.ById.Add(tag.Id, tag);
                tables.ByKey.Add(NaturalKey(tag), tag.Id);
            }

            return tags.Count;
        });

        return Task.CompletedTask;
    }

    public Task<int> RemoveSourceAsync(Guid projectId, Guid sourceId, CancellationToken cancellationToken = default)
    {
        TagRegistryRules.RequireId(projectId, "projectId");
        TagRegistryRules.RequireId(sourceId, "sourceId");
        cancellationToken.ThrowIfCancellationRequested();
        var removed = _store.Execute(tables =>
        {
            var doomed = tables.ById.Values
                .Where(tag => tag.ProjectId == projectId && tag.SourceId == sourceId)
                .ToList();
            foreach (var tag in doomed)
            {
                tables.ById.Remove(tag.Id);
                tables.ByKey.Remove(NaturalKey(tag));
            }

            return doomed.Count;
        });
        return Task.FromResult(removed);
    }

    private static TagNaturalKey NaturalKey(TagDefinition tag) => new(tag.ProjectId, tag.SourceId, tag.Key);
}

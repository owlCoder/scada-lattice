namespace ScadaLattice.Domain.Tags;

/// <summary>
/// Persistence-independent checks shared by every <see cref="ITagRegistry"/> implementation.
/// </summary>
internal static class TagRegistryRules
{
    /// <summary>
    /// Checks a batch on its own: no null entries, unique ids, unique keys per project and source, one kind per source.
    /// </summary>
    public static void EnsureBatch(IReadOnlyCollection<TagDefinition> tags)
    {
        ArgumentNullException.ThrowIfNull(tags);

        var ids = new HashSet<Guid>();
        var keys = new HashSet<(Guid ProjectId, Guid SourceId, string Key)>();
        var kinds = new Dictionary<(Guid ProjectId, Guid SourceId), TagSourceKind>();

        foreach (var tag in tags)
        {
            if (tag is null)
            {
                throw new ArgumentException("The tag list cannot contain null entries.", nameof(tags));
            }

            if (!ids.Add(tag.Id))
            {
                throw new DuplicateTagException(tag.Id);
            }

            if (!keys.Add((tag.ProjectId, tag.SourceId, tag.Key)))
            {
                throw new DuplicateTagException(tag.ProjectId, tag.SourceId, tag.Key);
            }

            if (kinds.TryGetValue((tag.ProjectId, tag.SourceId), out var kind))
            {
                EnsureSourceKind(kind, tag);
            }
            else
            {
                kinds.Add((tag.ProjectId, tag.SourceId), tag.SourceKind);
            }
        }
    }

    /// <summary>Rejects an empty identifier passed to a registry operation, as the project repository does.</summary>
    public static Guid RequireId(Guid id, string field)
    {
        if (id == Guid.Empty)
        {
            throw new InvalidTagDefinitionException(field, "Identifier is required.");
        }

        return id;
    }

    /// <summary>Rejects a tag whose source is already known with another kind.</summary>
    public static void EnsureSourceKind(TagSourceKind existing, TagDefinition incoming)
    {
        if (existing != incoming.SourceKind)
        {
            throw new TagSourceKindConflictException(incoming.ProjectId, incoming.SourceId, existing, incoming.SourceKind);
        }
    }
}

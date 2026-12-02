namespace ScadaLattice.Domain.Tags;

/// <summary>
/// Port for storing tag definitions. Used by the module that creates sources (simulator instances, datasets)
/// and by the tag section of project export/import. Other modules depend on <see cref="ITagLookup"/>.
/// </summary>
/// <remarks>
/// Definitions are immutable; there is no update. Adding or removing tags is a configuration change:
/// the caller records it through <c>IProjectLookup.RecordConfigurationChangeAsync</c> in the same unit of work.
/// </remarks>
public interface ITagRegistry : ITagLookup
{
    /// <summary>
    /// Adds all tags or none. A repeated id, a repeated key within one project and source, or a source used with
    /// two kinds fails with <see cref="DuplicateTagException"/> or <see cref="TagSourceKindConflictException"/>,
    /// whether the clash is inside the batch or with stored tags. An empty batch writes nothing.
    /// </summary>
    Task AddAsync(IReadOnlyCollection<TagDefinition> tags, CancellationToken cancellationToken = default);

    /// <summary>
    /// Removes every tag of one source of a project and returns how many were removed. Removing again returns 0.
    /// An empty identifier fails with <see cref="InvalidTagDefinitionException"/>.
    /// </summary>
    Task<int> RemoveSourceAsync(Guid projectId, Guid sourceId, CancellationToken cancellationToken = default);
}

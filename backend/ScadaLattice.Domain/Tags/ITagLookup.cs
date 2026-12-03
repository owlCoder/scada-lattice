namespace ScadaLattice.Domain.Tags;

/// <summary>
/// Read-only port for modules that use tags: telemetry intake, HMI binding, alarms and history.
/// Every query is scoped to a project: a tag of another project behaves as missing (project boundary, SC-S4).
/// An empty identifier fails with <see cref="InvalidTagDefinitionException"/> whose <c>Field</c> names the argument.
/// </summary>
public interface ITagLookup
{
    /// <summary>The tag with this id in this project, or null.</summary>
    Task<TagDefinition?> GetAsync(Guid projectId, Guid tagId, CancellationToken cancellationToken = default);

    /// <summary>
    /// The tag with this key in this project and source, or null. Used to resolve the text tag id of telemetry.
    /// An invalid key fails with <see cref="InvalidTagKeyException"/>.
    /// </summary>
    Task<TagDefinition?> FindAsync(Guid projectId, Guid sourceId, string key, CancellationToken cancellationToken = default);

    /// <summary>Tags of the project, or of one of its sources, ordered by source id and then key (ordinal).</summary>
    Task<IReadOnlyList<TagDefinition>> ListAsync(
        Guid projectId,
        Guid? sourceId = null,
        CancellationToken cancellationToken = default);
}

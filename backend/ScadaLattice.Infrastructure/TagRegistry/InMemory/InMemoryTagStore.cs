using ScadaLattice.Domain.Tags;
using ScadaLattice.Infrastructure.ProjectRepository.InMemory;

namespace ScadaLattice.Infrastructure.TagRegistry.InMemory;

/// <summary>
/// Process-local tag definitions for tests and local development. Definitions are immutable, so they are shared without copying.
/// As an <see cref="IInMemoryTransactionParticipant"/> it is restored together with projects when an
/// <see cref="InMemoryUnitOfWork"/> fails. Writes made outside that unit of work while it runs are not isolated from its rollback.
/// </summary>
public sealed class InMemoryTagStore : IInMemoryTransactionParticipant
{
    private readonly object _gate = new();
    private TagTables _tables = new();

    public object Capture()
    {
        lock (_gate)
        {
            return _tables.Clone();
        }
    }

    public void Restore(object snapshot)
    {
        if (snapshot is not TagTables tables)
        {
            throw new ArgumentException("The snapshot was not captured by a tag store.", nameof(snapshot));
        }

        lock (_gate)
        {
            _tables = tables.Clone();
        }
    }

    /// <summary>Runs a read or a complete check-and-write under one lock.</summary>
    internal T Execute<T>(Func<TagTables, T> action)
    {
        lock (_gate)
        {
            return action(_tables);
        }
    }
}

internal readonly record struct TagNaturalKey(Guid ProjectId, Guid SourceId, string Key);

internal sealed class TagTables
{
    public Dictionary<Guid, TagDefinition> ById { get; } = new();

    public Dictionary<TagNaturalKey, Guid> ByKey { get; } = new();

    public TagTables Clone()
    {
        var copy = new TagTables();
        foreach (var (id, tag) in ById)
        {
            copy.ById.Add(id, tag);
        }

        foreach (var (key, id) in ByKey)
        {
            copy.ByKey.Add(key, id);
        }

        return copy;
    }
}

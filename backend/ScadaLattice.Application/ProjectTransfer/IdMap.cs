namespace ScadaLattice.Application.ProjectTransfer;

public sealed class IdMap : IIdMap
{
    private readonly Dictionary<(string Kind, Guid SourceId), Guid> _ids = new();
    private readonly Func<Guid> _newId;

    public IdMap()
        : this(Guid.NewGuid)
    {
    }

    public IdMap(Func<Guid> newId)
    {
        _newId = newId ?? throw new ArgumentNullException(nameof(newId));
    }

    public Guid Map(string kind, Guid sourceId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(kind);
        if (sourceId == Guid.Empty)
        {
            throw new ArgumentException("A source identifier is required.", nameof(sourceId));
        }

        var key = (kind, sourceId);
        if (_ids.TryGetValue(key, out var mapped))
        {
            return mapped;
        }

        mapped = _newId();
        if (mapped == Guid.Empty)
        {
            throw new InvalidOperationException("A generated identifier cannot be empty.");
        }

        _ids.Add(key, mapped);
        return mapped;
    }
}

using ScadaLattice.Domain.Datasets;
using ScadaLattice.Infrastructure.ProjectRepository.InMemory;

namespace ScadaLattice.Infrastructure.Datasets.InMemory;

/// <summary>
/// Holds imported datasets in memory (SC-11). It takes part in the in-memory unit of work, so a failed import
/// leaves no dataset behind, just as it leaves no tags behind.
/// </summary>
public sealed class InMemoryDatasetStore : IInMemoryTransactionParticipant
{
    private readonly object _gate = new();
    private Dictionary<Guid, Dataset> _datasets = new();

    public object Capture()
    {
        lock (_gate)
        {
            // Datasets cannot change, so copying the dictionary is enough.
            return new Dictionary<Guid, Dataset>(_datasets);
        }
    }

    public void Restore(object snapshot)
    {
        if (snapshot is not Dictionary<Guid, Dataset> datasets)
        {
            throw new ArgumentException("The snapshot was not captured by a dataset store.", nameof(snapshot));
        }

        lock (_gate)
        {
            _datasets = new Dictionary<Guid, Dataset>(datasets);
        }
    }

    internal T Read<T>(Func<IReadOnlyDictionary<Guid, Dataset>, T> read)
    {
        lock (_gate)
        {
            return read(_datasets);
        }
    }

    internal void Write(Action<Dictionary<Guid, Dataset>> write)
    {
        lock (_gate)
        {
            write(_datasets);
        }
    }
}

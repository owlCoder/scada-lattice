using ScadaLattice.Domain.Datasets;

namespace ScadaLattice.Infrastructure.Datasets.InMemory;

/// <summary>
/// <see cref="IDatasetRepository"/> over an <see cref="InMemoryDatasetStore"/> (SC-11).
/// </summary>
public sealed class InMemoryDatasetRepository : IDatasetRepository
{
    private readonly InMemoryDatasetStore _store;

    public InMemoryDatasetRepository(InMemoryDatasetStore store)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
    }

    public Task<Dataset?> GetAsync(Guid id, CancellationToken cancellationToken = default)
    {
        RequireId(id, nameof(id));
        cancellationToken.ThrowIfCancellationRequested();
        var dataset = _store.Read(datasets => datasets.GetValueOrDefault(id));
        return Task.FromResult(dataset);
    }

    public Task AddAsync(Dataset dataset, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dataset);
        cancellationToken.ThrowIfCancellationRequested();
        _store.Write(datasets =>
        {
            if (!datasets.TryAdd(dataset.Id, dataset))
            {
                throw new DuplicateDatasetException(dataset.Id);
            }
        });
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<Dataset>> ListAsync(Guid projectId, CancellationToken cancellationToken = default)
    {
        RequireId(projectId, nameof(projectId));
        cancellationToken.ThrowIfCancellationRequested();
        var datasets = _store.Read(all => (IReadOnlyList<Dataset>)all.Values
            .Where(dataset => dataset.ProjectId == projectId)
            .OrderBy(dataset => dataset.ImportedAt)
            .ThenBy(dataset => dataset.Id)
            .ToList()
            .AsReadOnly());
        return Task.FromResult(datasets);
    }

    private static void RequireId(Guid value, string name)
    {
        if (value == Guid.Empty)
        {
            throw new ArgumentException("An id is required.", name);
        }
    }
}

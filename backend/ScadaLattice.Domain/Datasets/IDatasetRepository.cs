namespace ScadaLattice.Domain.Datasets;

/// <summary>
/// Stores imported datasets (SC-11). A dataset is added once and never changed.
/// </summary>
public interface IDatasetRepository
{
    /// <summary>Returns the dataset with <paramref name="id"/>, or <c>null</c> when there is none.</summary>
    Task<Dataset?> GetAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Adds a new dataset. Fails with <see cref="DuplicateDatasetException"/> when a dataset with the same id exists.
    /// </summary>
    Task AddAsync(Dataset dataset, CancellationToken cancellationToken = default);

    /// <summary>Returns the datasets of a project, oldest import first.</summary>
    Task<IReadOnlyList<Dataset>> ListAsync(Guid projectId, CancellationToken cancellationToken = default);
}

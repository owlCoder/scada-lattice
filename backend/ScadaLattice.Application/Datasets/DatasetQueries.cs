using ScadaLattice.Domain.Datasets;

namespace ScadaLattice.Application.Datasets;

/// <summary>Reads the datasets of a project (SC-11). The caller checks access to the project first.</summary>
public sealed class DatasetQueries
{
    private readonly IDatasetRepository _datasets;

    public DatasetQueries(IDatasetRepository datasets)
    {
        _datasets = datasets ?? throw new ArgumentNullException(nameof(datasets));
    }

    /// <summary>The datasets of the project, oldest import first.</summary>
    public Task<IReadOnlyList<Dataset>> ListAsync(Guid projectId, CancellationToken cancellationToken = default) =>
        _datasets.ListAsync(projectId, cancellationToken);

    /// <summary>The dataset, when it belongs to the project.</summary>
    /// <exception cref="DatasetNotFoundException">There is no such dataset in the project.</exception>
    public async Task<Dataset> GetAsync(Guid projectId, Guid datasetId, CancellationToken cancellationToken = default)
    {
        var dataset = await _datasets.GetAsync(datasetId, cancellationToken).ConfigureAwait(false);
        if (dataset is null || dataset.ProjectId != projectId)
        {
            throw new DatasetNotFoundException(datasetId);
        }

        return dataset;
    }
}
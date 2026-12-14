using ScadaLattice.Application.Datasets;

namespace ScadaLattice.DatasetTests.Support;

/// <summary>
/// A file store whose stored files cannot be opened. It stands for the file being gone, locked by another
/// process or no longer readable by the time a replay is started - everything an import cannot promise about a
/// file it wrote minutes ago. Only <see cref="OpenRead"/> fails; the import itself runs on the real store.
/// </summary>
internal sealed class UnreadableDatasetFileStore(IDatasetFileStore inner) : IDatasetFileStore
{
    public Task<StagedDatasetFile> StageAsync(Guid datasetId, Stream content, CancellationToken cancellationToken = default) =>
        inner.StageAsync(datasetId, content, cancellationToken);

    public Stream OpenStaged(StagedDatasetFile staged) => inner.OpenStaged(staged);

    public Task CommitAsync(StagedDatasetFile staged, CancellationToken cancellationToken = default) =>
        inner.CommitAsync(staged, cancellationToken);

    public Task DiscardAsync(StagedDatasetFile staged, CancellationToken cancellationToken = default) =>
        inner.DiscardAsync(staged, cancellationToken);

    public Stream OpenRead(Guid datasetId) => throw new IOException("The dataset file cannot be opened.");

    public string ComputeSha256(Guid datasetId) => inner.ComputeSha256(datasetId);
}

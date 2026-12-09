namespace ScadaLattice.Application.Datasets;

/// <summary>
/// Keeps the original dataset files (SC-11). An import first stages the file, reads and checks the staged copy,
/// and commits it only when the whole import succeeds. A committed file is never changed again: it is opened only
/// for reading, so its SHA-256 stays the same before and after a replay.
/// </summary>
public interface IDatasetFileStore
{
    /// <summary>Writes <paramref name="content"/> to temporary storage and computes its SHA-256 while writing.</summary>
    Task<StagedDatasetFile> StageAsync(Guid datasetId, Stream content, CancellationToken cancellationToken = default);

    /// <summary>Opens a staged file for reading.</summary>
    Stream OpenStaged(StagedDatasetFile staged);

    /// <summary>
    /// Moves a staged file to permanent storage and makes it read-only. Fails with
    /// <see cref="Domain.Datasets.DuplicateDatasetException"/> when a file for the same dataset is already stored.
    /// </summary>
    Task CommitAsync(StagedDatasetFile staged, CancellationToken cancellationToken = default);

    /// <summary>Deletes a staged file. Does nothing when the file is already gone.</summary>
    Task DiscardAsync(StagedDatasetFile staged, CancellationToken cancellationToken = default);

    /// <summary>Opens the stored file of a dataset for reading.</summary>
    Stream OpenRead(Guid datasetId);

    /// <summary>Reads the stored file of a dataset again and returns its SHA-256 as lowercase hex.</summary>
    string ComputeSha256(Guid datasetId);
}

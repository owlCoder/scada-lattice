namespace ScadaLattice.Domain.Datasets;

/// <summary>
/// A dataset with the same id is already stored. A stored dataset is never overwritten.
/// </summary>
public sealed class DuplicateDatasetException : DatasetException
{
    public const string ErrorCode = "DATASET_ALREADY_EXISTS";

    public DuplicateDatasetException(Guid datasetId)
        : base(ErrorCode, $"Dataset {datasetId} already exists.")
    {
        DatasetId = datasetId;
    }

    public Guid DatasetId { get; }
}

namespace ScadaLattice.Domain.Datasets;

/// <summary>
/// The dataset does not exist, or it belongs to another project. Both are reported the same way, so a caller
/// cannot learn about datasets of a project it was not asked about.
/// </summary>
public sealed class DatasetNotFoundException : DatasetException
{
    public const string ErrorCode = "DATASET_NOT_FOUND";

    public DatasetNotFoundException(Guid datasetId)
        : base(ErrorCode, $"Dataset {datasetId} was not found.")
    {
        DatasetId = datasetId;
    }

    public Guid DatasetId { get; }
}
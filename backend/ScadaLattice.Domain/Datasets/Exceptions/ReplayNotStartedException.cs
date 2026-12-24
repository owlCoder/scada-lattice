namespace ScadaLattice.Domain.Datasets;

/// <summary>
/// A replay command or a status request arrived for a dataset that has never been started.
/// </summary>
public sealed class ReplayNotStartedException : DatasetException
{
    public const string ErrorCode = "REPLAY_NOT_STARTED";

    public ReplayNotStartedException(Guid datasetId)
        : base(ErrorCode, $"Dataset {datasetId} has no replay.")
    {
        DatasetId = datasetId;
    }

    public Guid DatasetId { get; }
}
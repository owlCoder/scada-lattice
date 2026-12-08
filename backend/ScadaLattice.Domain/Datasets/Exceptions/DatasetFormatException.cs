namespace ScadaLattice.Domain.Datasets;

/// <summary>
/// The file cannot be read as a dataset at all, for example it has no header row, two columns with the same
/// name or no timestamp column. Problems in single rows are reported as <see cref="RowIssue"/> instead.
/// </summary>
public sealed class DatasetFormatException : DatasetException
{
    public const string ErrorCode = "DATASET_FORMAT_INVALID";

    public DatasetFormatException(string message)
        : base(ErrorCode, message)
    {
    }
}
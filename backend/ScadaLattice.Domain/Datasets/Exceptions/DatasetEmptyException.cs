namespace ScadaLattice.Domain.Datasets;

/// <summary>
/// The file is a dataset, but none of its rows is valid, so there is nothing to replay. <see cref="RowIssues"/>
/// tells why each row was skipped; it is empty when the file has only a header.
/// </summary>
public sealed class DatasetEmptyException : DatasetException
{
    public const string ErrorCode = "DATASET_EMPTY";

    public DatasetEmptyException(IReadOnlyList<RowIssue> rowIssues)
        : base(ErrorCode, "The dataset has no valid rows.")
    {
        ArgumentNullException.ThrowIfNull(rowIssues);
        RowIssues = rowIssues;
    }

    public IReadOnlyList<RowIssue> RowIssues { get; }
}

namespace ScadaLattice.Domain.Datasets;

/// <summary>
/// A dataset request is incomplete or malformed before any rule of the dataset is checked: no file, a mapping
/// that is not valid JSON, an unknown replay speed or a segment that ends before it begins. <see cref="Field"/>
/// names the part of the request. The message never repeats the submitted value.
/// </summary>
public sealed class InvalidDatasetRequestException : DatasetException
{
    public const string ErrorCode = "DATASET_REQUEST_INVALID";

    public InvalidDatasetRequestException(string field, string message)
        : base(ErrorCode, message)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(field);
        Field = field;
    }

    public string Field { get; }
}
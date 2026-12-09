namespace ScadaLattice.Domain.Datasets;

/// <summary>
/// The column mapping does not fit the dataset, so nothing was imported. <see cref="Errors"/> holds every error
/// found by <see cref="DatasetMapping.Create"/>; warnings never stop an import.
/// </summary>
public sealed class DatasetMappingException : DatasetException
{
    public const string ErrorCode = "DATASET_MAPPING_INVALID";

    public DatasetMappingException(IReadOnlyList<MappingIssue> errors)
        : base(ErrorCode, "The column mapping does not match the dataset.")
    {
        ArgumentNullException.ThrowIfNull(errors);
        if (errors.Count == 0)
        {
            throw new ArgumentException("At least one error is required.", nameof(errors));
        }

        Errors = errors;
    }

    public IReadOnlyList<MappingIssue> Errors { get; }
}

namespace ScadaLattice.Application.ProjectTransfer;

/// <summary>
/// The import file is not a valid project export document. Nothing was written.
/// </summary>
public sealed class ImportFormatException : Exception
{
    public const string ErrorCode = "IMPORT_FORMAT_INVALID";

    public ImportFormatException(IReadOnlyList<ImportFormatError> errors)
        : base("The import file does not match the project export format.")
    {
        ArgumentNullException.ThrowIfNull(errors);
        if (errors.Count == 0)
        {
            throw new ArgumentException("At least one error is required.", nameof(errors));
        }

        Errors = errors;
    }

    public IReadOnlyList<ImportFormatError> Errors { get; }

    public string Code => ErrorCode;
}

/// <summary>
/// One format problem. Path uses JSON path notation; message does not contain submitted values.
/// </summary>
public sealed record ImportFormatError(string Path, string Message);

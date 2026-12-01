namespace ScadaLattice.Application.ProjectTransfer;

/// <summary>
/// The import file exceeds the allowed size. Nothing was read or written.
/// </summary>
public sealed class ImportTooLargeException : Exception
{
    public const string ErrorCode = "IMPORT_TOO_LARGE";

    public ImportTooLargeException(long maxBytes)
        : base("The import file is too large.")
    {
        MaxBytes = maxBytes;
    }

    public long MaxBytes { get; }

    public string Code => ErrorCode;
}

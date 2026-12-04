namespace ScadaLattice.Application.ProjectTransfer;

/// <summary>
/// The content of a well-formed export file does not match its checksum, so the file was changed after export.
/// </summary>
public sealed class ChecksumMismatchException : ProjectTransferException
{
    public const string ErrorCode = "CHECKSUM_MISMATCH";

    public ChecksumMismatchException()
        : base(ErrorCode, "The export file content does not match its checksum.")
    {
    }
}

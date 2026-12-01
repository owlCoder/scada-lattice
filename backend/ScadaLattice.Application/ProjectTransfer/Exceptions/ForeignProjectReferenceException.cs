namespace ScadaLattice.Application.ProjectTransfer;

/// <summary>
/// Section data refers to a project other than the one the document was exported from.
/// </summary>
public sealed class ForeignProjectReferenceException : ProjectTransferException
{
    public const string ErrorCode = "FOREIGN_PROJECT_REFERENCE";

    public ForeignProjectReferenceException(string section)
        : base(ErrorCode, "The export document refers to another project.")
    {
        Section = section;
    }

    public string Section { get; }
}

namespace ScadaLattice.Application.ProjectTransfer;

/// <summary>
/// Section data refers to an element that is not defined anywhere in the document.
/// </summary>
public sealed class DanglingReferenceException : ProjectTransferException
{
    public const string ErrorCode = "DANGLING_REFERENCE";

    public DanglingReferenceException(string section, string kind)
        : base(ErrorCode, "The export document refers to an element it does not contain.")
    {
        Section = section;
        Kind = kind;
    }

    public string Section { get; }

    public string Kind { get; }
}

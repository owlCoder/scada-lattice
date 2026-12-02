namespace ScadaLattice.Application.ProjectTransfer;

/// <summary>
/// A well-formed export document violates a transfer rule. Nothing was written.
/// </summary>
public abstract class ProjectTransferException : Exception
{
    protected ProjectTransferException(string code, string message)
        : base(message)
    {
        Code = code;
    }

    public string Code { get; }
}

namespace ScadaLattice.Application.Exceptions;

/// <summary>
/// The authenticated caller does not have permission to perform the operation.
/// </summary>
public sealed class ForbiddenException : Exception
{
    public const string ErrorCode = "FORBIDDEN";

    public ForbiddenException()
        : base("You do not have permission to perform this operation.")
    {
    }

    public string Code => ErrorCode;
}

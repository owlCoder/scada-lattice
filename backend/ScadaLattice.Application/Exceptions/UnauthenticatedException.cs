namespace ScadaLattice.Application.Exceptions;

/// <summary>
/// The operation requires an authenticated caller.
/// </summary>
public sealed class UnauthenticatedException : Exception
{
    public const string ErrorCode = "UNAUTHENTICATED";

    public UnauthenticatedException()
        : base("Authentication is required.")
    {
    }

    public string Code => ErrorCode;
}

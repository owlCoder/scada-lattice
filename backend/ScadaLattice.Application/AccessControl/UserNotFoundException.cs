namespace ScadaLattice.Application.AccessControl;

public sealed class UserNotFoundException() : Exception("User was not found.")
{
    public const string ErrorCode = "USER_NOT_FOUND";

    public string Code => ErrorCode;
}

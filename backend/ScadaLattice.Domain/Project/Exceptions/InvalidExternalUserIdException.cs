namespace ScadaLattice.Domain.Project;

public sealed class InvalidExternalUserIdException : ProjectException
{
    public const string ErrorCode = "INVALID_USER_ID";

    public InvalidExternalUserIdException(string message)
        : base(ErrorCode, message)
    {
    }
}

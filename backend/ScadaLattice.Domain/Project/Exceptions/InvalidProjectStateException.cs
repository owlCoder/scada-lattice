namespace ScadaLattice.Domain.Project;

public sealed class InvalidProjectStateException : ProjectException
{
    public const string ErrorCode = "INVALID_PROJECT_STATE";

    public InvalidProjectStateException(string message)
        : base(ErrorCode, message)
    {
    }
}

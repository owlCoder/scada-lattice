namespace ScadaLattice.Domain.AccessControl;

public sealed class InvalidProjectRoleException() : Exception("Unknown project role.")
{
    public const string ErrorCode = "INVALID_PROJECT_ROLE";

    public string Code => ErrorCode;
}

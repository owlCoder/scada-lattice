namespace ScadaLattice.Domain.Commands;

/// <summary>
/// The simulator instance does not exist in the project, or the caller may not see it. The API answers 404 in both
/// cases so it never reveals an instance of another project. The code matches SC-02's instance-not-found code.
/// </summary>
public sealed class CommandInstanceNotFoundException : CommandException
{
    public const string ErrorCode = "INSTANCE_NOT_FOUND";

    public CommandInstanceNotFoundException()
        : base(ErrorCode, "The simulator instance was not found.")
    {
    }
}

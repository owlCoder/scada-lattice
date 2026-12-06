namespace ScadaLattice.Domain.Commands;

/// <summary>
/// The command execution does not exist in this project and instance, or the caller may not see it (404).
/// </summary>
public sealed class CommandExecutionNotFoundException : CommandException
{
    public const string ErrorCode = "COMMAND_EXECUTION_NOT_FOUND";

    public CommandExecutionNotFoundException()
        : base(ErrorCode, "The command execution was not found.")
    {
    }
}

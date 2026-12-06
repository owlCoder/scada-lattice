namespace ScadaLattice.Domain.Commands;

/// <summary>The simulator definition of the instance does not declare this command. Nothing was executed.</summary>
public sealed class UnknownCommandException : CommandException
{
    public const string ErrorCode = "COMMAND_UNKNOWN";

    public UnknownCommandException()
        : base(ErrorCode, "The simulator does not support this command.")
    {
    }
}

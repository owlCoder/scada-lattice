namespace ScadaLattice.Domain.Commands;

/// <summary>
/// A command execution would break a model rule: a missing identifier, a timestamp that is not UTC or precedes
/// the receive time, a missing reason, or a status change the lifecycle does not allow.
/// </summary>
public sealed class InvalidCommandExecutionException : CommandException
{
    public const string ErrorCode = "COMMAND_EXECUTION_INVALID";

    public InvalidCommandExecutionException(string message)
        : base(ErrorCode, message)
    {
    }
}

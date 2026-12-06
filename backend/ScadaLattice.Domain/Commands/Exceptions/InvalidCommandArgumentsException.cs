namespace ScadaLattice.Domain.Commands;

/// <summary>
/// The command arguments do not match the declaration: an argument is missing, not declared, or of the wrong type.
/// <see cref="Argument"/> names it, for example <c>enabled</c>. The message never repeats the submitted value.
/// Nothing was executed.
/// </summary>
public sealed class InvalidCommandArgumentsException : CommandException
{
    public const string ErrorCode = "COMMAND_ARGS_INVALID";

    public InvalidCommandArgumentsException(string argument, string message)
        : base(ErrorCode, message)
    {
        Argument = argument;
    }

    public string Argument { get; }
}

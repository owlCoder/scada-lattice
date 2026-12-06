namespace ScadaLattice.Domain.Commands;

/// <summary>
/// The command arguments do not match the declaration: an argument is missing, not declared, or of the wrong type.
/// <see cref="Argument"/> names it, for example <c>enabled</c>, or is <c>args</c> for an argument the command does not
/// declare. The message never repeats the submitted value or an undeclared name.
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

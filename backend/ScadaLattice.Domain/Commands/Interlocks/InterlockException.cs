namespace ScadaLattice.Domain.Commands.Interlocks;

/// <summary>
/// Base type for interlock-model failures. It is a <see cref="CommandException"/>, so callers map <see cref="CommandException.Code"/>
/// to the API contract in the same way. This assembly does not know about HTTP. Messages do not contain submitted values.
/// </summary>
/// <remarks>
/// A rule that blocks a command is not an exception: <see cref="InterlockEvaluator"/> returns a blocked
/// <see cref="InterlockDecision"/>. These exceptions report invalid rule configuration and storage failures.
/// </remarks>
public abstract class InterlockException : CommandException
{
    protected InterlockException(string code, string message)
        : base(code, message)
    {
    }
}

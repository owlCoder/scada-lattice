namespace ScadaLattice.Domain.Commands;

/// <summary>
/// Base type for command failures. Callers map <see cref="Code"/> to the API contract;
/// this assembly does not know about HTTP. Messages do not contain submitted values.
/// </summary>
public abstract class CommandException : Exception
{
    protected CommandException(string code, string message)
        : base(message)
    {
        Code = code;
    }

    protected CommandException(string code, string message, Exception? innerException)
        : base(message, innerException)
    {
        Code = code;
    }

    public string Code { get; }
}

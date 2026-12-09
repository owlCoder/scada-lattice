namespace ScadaLattice.Domain.HMI.Exceptions;

public sealed class InvalidScreenDefinitionException : ScreenDomainException
{
    public InvalidScreenDefinitionException(string field, string message)
        : base("INVALID_SCREEN_DEFINITION", $"{field}: {message}")
    {
        Field = field;
    }

    public string Field { get; }
}

namespace ScadaLattice.Domain.HMI.Exceptions;

public sealed class InvalidScreenDefinitionJsonException : ScreenDomainException
{
    public InvalidScreenDefinitionJsonException(string message, Exception? innerException = null)
        : base("INVALID_SCREEN_DEFINITION_JSON", message, innerException)
    {
    }
}

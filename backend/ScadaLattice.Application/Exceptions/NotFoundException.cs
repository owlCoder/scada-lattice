namespace ScadaLattice.Application.Exceptions;

public sealed class NotFoundException : Exception
{
    public const string ErrorCode = "NOT_FOUND";

    public NotFoundException() : base("The requested resource was not found.")
    {
    }

    public string Code => ErrorCode;
}

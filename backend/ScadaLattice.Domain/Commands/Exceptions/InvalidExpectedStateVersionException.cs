namespace ScadaLattice.Domain.Commands;

/// <summary>
/// The request's expected state version is missing or below 1. It is a bad request (400), not a model rule failure.
/// Nothing was recorded or executed.
/// </summary>
public sealed class InvalidExpectedStateVersionException : CommandException
{
    public const string ErrorCode = "STATE_VERSION_INVALID";

    public InvalidExpectedStateVersionException()
        : base(ErrorCode, "Expected state version must be at least 1.")
    {
    }
}

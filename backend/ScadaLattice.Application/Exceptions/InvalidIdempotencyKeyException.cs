namespace ScadaLattice.Application.Exceptions;

/// <summary>
/// The operation's idempotency key is missing or does not satisfy the input rules.
/// </summary>
public sealed class InvalidIdempotencyKeyException : Exception
{
    public const string ErrorCode = "IDEMPOTENCY_KEY_INVALID";

    public InvalidIdempotencyKeyException()
        : base("A valid idempotency key is required.")
    {
    }

    public string Code => ErrorCode;
}

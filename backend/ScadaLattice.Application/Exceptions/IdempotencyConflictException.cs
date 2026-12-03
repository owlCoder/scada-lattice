namespace ScadaLattice.Application.Exceptions;

/// <summary>
/// The same user and operation reused an idempotency key with different request data.
/// </summary>
public sealed class IdempotencyConflictException : Exception
{
    public const string ErrorCode = "IDEMPOTENCY_CONFLICT";

    public IdempotencyConflictException()
        : base("The idempotency key has already been used with different request data.")
    {
    }

    public string Code => ErrorCode;
}

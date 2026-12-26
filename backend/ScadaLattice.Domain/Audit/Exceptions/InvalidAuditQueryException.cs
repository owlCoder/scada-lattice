namespace ScadaLattice.Domain.Audit;

/// <summary>An audit search has a filter or paging value that cannot be used. The API layer maps this to HTTP 400.</summary>
public sealed class InvalidAuditQueryException : AuditException
{
    public const string ErrorCode = "AUDIT_QUERY_INVALID";

    public InvalidAuditQueryException(string message)
        : base(ErrorCode, message)
    {
    }
}

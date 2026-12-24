namespace ScadaLattice.Domain.Audit;

/// <summary>An audit event breaks a model rule, so it was not created.</summary>
public sealed class InvalidAuditEventException : AuditException
{
    public const string ErrorCode = "AUDIT_EVENT_INVALID";

    public InvalidAuditEventException(string message)
        : base(ErrorCode, message)
    {
    }
}

namespace ScadaLattice.Domain.Audit;

/// <summary>
/// Base type for audit-model failures. Callers map <see cref="Code"/> to the API contract;
/// this assembly does not know about HTTP.
/// </summary>
public abstract class AuditException : Exception
{
    protected AuditException(string code, string message)
        : base(message)
    {
        Code = code;
    }

    public string Code { get; }
}

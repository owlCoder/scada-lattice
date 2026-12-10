namespace ScadaLattice.Domain.Audit;

/// <summary>
/// How the audited action ended. Any outcome other than <see cref="Succeeded"/> carries a reason code.
/// </summary>
public enum AuditOutcome
{
    /// <summary>The action was carried out.</summary>
    Succeeded,

    /// <summary>The caller is not signed in or has no permission (HTTP 401 or 403).</summary>
    Denied,

    /// <summary>The action did not succeed for any other reason (400, 404, 409, 422, 503).</summary>
    Failed
}

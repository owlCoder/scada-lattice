namespace ScadaLattice.Application.AccessControl;

/// <summary>
/// Sends SC-12 access-control audit events (role changes, member removal, failed logins) to SC-09
/// without depending on its storage implementation. The SC-09 team supplies the real adapter.
/// </summary>
public interface IAccessControlAuditPort
{
    /// <summary>
    /// Completes when the audit service accepts the event.
    /// Delivery failures must be reported to the caller rather than silently ignored.
    /// </summary>
    Task WriteAsync(AccessControlAuditEvent auditEvent, CancellationToken cancellationToken = default);
}

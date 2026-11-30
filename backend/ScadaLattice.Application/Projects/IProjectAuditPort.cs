namespace ScadaLattice.Application.Projects;

/// <summary>
/// Sends project-operation audit events to SC-09 without depending on its storage implementation.
/// </summary>
public interface IProjectAuditPort
{
    /// <summary>
    /// Completes when the audit service accepts the event.
    /// Delivery failures must be reported to the caller rather than silently ignored.
    /// </summary>
    Task WriteAsync(ProjectAuditEvent auditEvent, CancellationToken cancellationToken = default);
}

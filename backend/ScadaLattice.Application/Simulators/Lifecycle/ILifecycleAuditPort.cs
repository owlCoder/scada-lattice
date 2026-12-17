namespace ScadaLattice.Application.Simulators.Lifecycle;

/// <summary>
/// Records the outcome of every lifecycle request, including denied and failed
/// ones. Implemented by an adapter over the SC-09 audit repository.
/// </summary>
public interface ILifecycleAuditPort
{
    /// <summary>
    /// Writes one audit event. Failures are thrown to the caller and are not
    /// silently ignored.
    /// </summary>
    Task WriteAsync(
        LifecycleAuditEvent auditEvent,
        CancellationToken cancellationToken = default);
}

namespace ScadaLattice.Application.HMI.Interfaces;

public interface IHmiAuditPort
{
    Task WriteAsync(HmiAuditEvent auditEvent, CancellationToken cancellationToken = default);
}

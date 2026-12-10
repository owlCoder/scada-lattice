using ScadaLattice.Application.Projects;
using ScadaLattice.Domain.Audit;

namespace ScadaLattice.Infrastructure.AuditRepository;

/// <summary>
/// Adapts the project module's audit port (SC-01) to the SC-09 audit store.
/// It converts <see cref="ProjectAuditEvent"/> to <see cref="AuditEvent"/> and appends it.
/// All model rules stay in <see cref="AuditEvent.Create"/>; a broken event is never stored.
/// </summary>
public sealed class ProjectAuditPortAdapter : IProjectAuditPort
{
    private readonly IAuditEventRepository _repository;

    public ProjectAuditPortAdapter(IAuditEventRepository repository)
    {
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
    }

    public async Task WriteAsync(ProjectAuditEvent auditEvent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(auditEvent);

        var mapped = AuditEvent.Create(
            id: auditEvent.EventId,
            occurredAt: auditEvent.OccurredAt,
            category: AuditCategory.Configuration,
            action: auditEvent.Action,
            outcome: MapOutcome(auditEvent.Outcome),
            correlationId: auditEvent.CorrelationId,
            actorId: auditEvent.ActorId,
            projectId: auditEvent.ResourceId,
            resourceId: auditEvent.ResourceId?.ToString("D"),
            reason: auditEvent.Reason);

        await _repository.AppendAsync(mapped, cancellationToken).ConfigureAwait(false);
    }

    private static AuditOutcome MapOutcome(string outcome) => outcome switch
    {
        "SUCCEEDED" => AuditOutcome.Succeeded,
        "DENIED" => AuditOutcome.Denied,
        "FAILED" => AuditOutcome.Failed,
        _ => throw new InvalidAuditEventException("Outcome must be SUCCEEDED, DENIED or FAILED.")
    };
}
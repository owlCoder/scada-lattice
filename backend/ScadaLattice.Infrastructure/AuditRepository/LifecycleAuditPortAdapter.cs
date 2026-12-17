using Microsoft.Extensions.DependencyInjection;
using ScadaLattice.Application.Simulators.Lifecycle;
using ScadaLattice.Domain.Audit;

namespace ScadaLattice.Infrastructure.AuditRepository;

/// <summary>Adapts the SC-03 lifecycle audit port to the SC-09 audit store (category Process).</summary>
public sealed class LifecycleAuditPortAdapter : ILifecycleAuditPort
{
    private readonly IAuditEventRepository _repository;

    public LifecycleAuditPortAdapter(IAuditEventRepository repository)
    {
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
    }

    public async Task WriteAsync(LifecycleAuditEvent auditEvent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(auditEvent);

        var mapped = AuditEvent.Create(
            id: auditEvent.EventId,
            occurredAt: auditEvent.OccurredAt,
            category: AuditCategory.Process,
            action: auditEvent.Action,
            outcome: AuditOutcomeText.Parse(auditEvent.Outcome),
            correlationId: auditEvent.CorrelationId,
            actorId: auditEvent.ActorId,
            projectId: auditEvent.ProjectId,
            instanceId: auditEvent.InstanceId,
            resourceId: auditEvent.InstanceId.ToString("D"),
            reason: auditEvent.Reason,
            previousState: AuditStateJson.Build(auditEvent.PreviousState, auditEvent.PreviousStateVersion),
            newState: AuditStateJson.Build(auditEvent.NewState, auditEvent.NewStateVersion));

        await _repository.AppendAsync(mapped, cancellationToken).ConfigureAwait(false);
    }
}

public static class LifecycleAuditPortServiceCollectionExtensions
{
    public static IServiceCollection AddLifecycleAuditPort(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddSingleton<ILifecycleAuditPort, LifecycleAuditPortAdapter>();
        return services;
    }
}
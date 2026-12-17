using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using ScadaLattice.Application.HMI;
using ScadaLattice.Application.HMI.Interfaces;
using ScadaLattice.Domain.Audit;

namespace ScadaLattice.Infrastructure.AuditRepository;

/// <summary>Adapts the SC-05 HMI audit port to the SC-09 audit store (category Configuration).</summary>
public sealed class HmiAuditPortAdapter : IHmiAuditPort
{
    private readonly IAuditEventRepository _repository;

    public HmiAuditPortAdapter(IAuditEventRepository repository)
    {
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
    }

    public async Task WriteAsync(HmiAuditEvent auditEvent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(auditEvent);

        var mapped = AuditEvent.Create(
            id: auditEvent.EventId,
            occurredAt: auditEvent.OccurredAt,
            category: AuditCategory.Configuration,
            action: auditEvent.Action,
            outcome: auditEvent.Outcome,
            correlationId: auditEvent.CorrelationId,
            actorId: string.IsNullOrWhiteSpace(auditEvent.ActorId) ? null : auditEvent.ActorId,
            projectId: auditEvent.ProjectId,
            resourceId: auditEvent.ResourceId?.ToString("D"),
            reason: auditEvent.Reason,
            newState: auditEvent.Details is { Count: > 0 } details ? JsonSerializer.Serialize(details) : null);

        await _repository.AppendAsync(mapped, cancellationToken).ConfigureAwait(false);
    }
}

public static class HmiAuditPortServiceCollectionExtensions
{
    public static IServiceCollection AddHmiAuditPort(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddSingleton<IHmiAuditPort, HmiAuditPortAdapter>();
        return services;
    }
}
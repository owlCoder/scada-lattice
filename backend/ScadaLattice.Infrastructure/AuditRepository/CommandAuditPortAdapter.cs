using Microsoft.Extensions.DependencyInjection;
using ScadaLattice.Application.Commands;
using ScadaLattice.Domain.Audit;

namespace ScadaLattice.Infrastructure.AuditRepository;

/// <summary>Adapts the SC-06 command audit port to the SC-09 audit store (category Process).</summary>
public sealed class CommandAuditPortAdapter : ICommandAuditPort
{
    private readonly IAuditEventRepository _repository;

    public CommandAuditPortAdapter(IAuditEventRepository repository)
    {
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
    }

    public async Task WriteAsync(CommandAuditEvent auditEvent, CancellationToken cancellationToken = default)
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
            resourceId: auditEvent.CommandExecutionId?.ToString("D") ?? auditEvent.CommandId,
            reason: auditEvent.Reason,
            previousState: AuditStateJson.Build(null, auditEvent.PreviousStateVersion),
            newState: AuditStateJson.Build(null, auditEvent.NewStateVersion));

        await _repository.AppendAsync(mapped, cancellationToken).ConfigureAwait(false);
    }
}

public static class CommandAuditPortServiceCollectionExtensions
{
    public static IServiceCollection AddCommandAuditPort(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddSingleton<ICommandAuditPort, CommandAuditPortAdapter>();
        return services;
    }
}
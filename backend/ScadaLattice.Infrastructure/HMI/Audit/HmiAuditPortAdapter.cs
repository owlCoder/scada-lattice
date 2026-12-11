using System.Globalization;
using System.Text.Json;
using ScadaLattice.Application.HMI;
using ScadaLattice.Application.HMI.Interfaces;
using ScadaLattice.Domain.Audit;

namespace ScadaLattice.Infrastructure.HMI.Audit;

public sealed class HmiAuditPortAdapter : IHmiAuditPort
{
    private readonly IAuditEventRepository _repository;

    public HmiAuditPortAdapter(IAuditEventRepository repository)
    {
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
    }

    public Task WriteAsync(HmiAuditEvent auditEvent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(auditEvent);

        var previousEditVersion = GetEditVersion(auditEvent.Details, "previousEditVersion");
        var newEditVersion = GetEditVersion(auditEvent.Details, "newEditVersion");
        var mapped = AuditEvent.Create(
            id: auditEvent.EventId,
            occurredAt: auditEvent.OccurredAt,
            category: AuditCategory.Configuration,
            action: auditEvent.Action,
            outcome: auditEvent.Outcome,
            correlationId: auditEvent.CorrelationId,
            actorId: auditEvent.ActorId,
            projectId: auditEvent.ProjectId,
            resourceId: auditEvent.ResourceId?.ToString("D"),
            reason: auditEvent.Reason,
            previousState: ToState(previousEditVersion),
            newState: ToState(newEditVersion),
            version: newEditVersion?.ToString(CultureInfo.InvariantCulture));

        return _repository.AppendAsync(mapped, cancellationToken);
    }

    private static int? GetEditVersion(IReadOnlyDictionary<string, string>? details, string key)
    {
        if (details is null || !details.TryGetValue(key, out var value))
        {
            return null;
        }

        if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var version) || version < 1)
        {
            throw new InvalidAuditEventException($"Detail '{key}' must be a positive edit version.");
        }

        return version;
    }

    private static string? ToState(int? editVersion) =>
        editVersion is null ? null : JsonSerializer.Serialize($"editVersion={editVersion.Value}");
}

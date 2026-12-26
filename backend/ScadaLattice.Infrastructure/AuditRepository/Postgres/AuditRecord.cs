namespace ScadaLattice.Infrastructure.AuditRepository.Postgres;

/// <summary>One row of the <c>audit</c> table. Enums are stored as upper-case text, states as jsonb.</summary>
public sealed class AuditRecord
{
    public Guid Id { get; set; }

    public DateTimeOffset OccurredAt { get; set; }

    public string Category { get; set; } = string.Empty;

    public string Action { get; set; } = string.Empty;

    public string Outcome { get; set; } = string.Empty;

    public string CorrelationId { get; set; } = string.Empty;

    public string? ActorId { get; set; }

    public Guid? ProjectId { get; set; }

    public Guid? InstanceId { get; set; }

    public string? ResourceId { get; set; }

    public string? Reason { get; set; }

    public string? PreviousState { get; set; }

    public string? NewState { get; set; }

    public string? Version { get; set; }
}

namespace ScadaLattice.Infrastructure.AlarmRepository.Postgres;

/// <summary>EF persistence shape for an alarm rule. It is intentionally separate from the domain aggregate.</summary>
public sealed class AlarmRuleRecord
{
    public Guid Id { get; set; }

    public Guid ProjectId { get; set; }

    public Guid? InstanceId { get; set; }

    public string Name { get; set; } = string.Empty;

    public string? Description { get; set; }

    public string ConditionJson { get; set; } = string.Empty;

    public string Severity { get; set; } = string.Empty;

    public int Priority { get; set; }

    public bool Enabled { get; set; }

    public int Version { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}

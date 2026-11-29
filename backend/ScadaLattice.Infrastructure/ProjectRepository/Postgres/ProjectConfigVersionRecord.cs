namespace ScadaLattice.Infrastructure.ProjectRepository.Postgres;

public sealed class ProjectConfigVersionRecord
{
    public Guid ProjectId { get; set; }

    public int Version { get; set; }

    public string ChangedBy { get; set; } = string.Empty;

    public DateTimeOffset OccurredAt { get; set; }

    public string Reason { get; set; } = string.Empty;

    public ProjectRecord? Project { get; set; }
}

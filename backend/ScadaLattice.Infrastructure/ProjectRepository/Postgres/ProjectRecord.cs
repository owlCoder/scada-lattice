namespace ScadaLattice.Infrastructure.ProjectRepository.Postgres;

public sealed class ProjectRecord
{
    public Guid Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public int ConfigVersion { get; set; }

    public string Status { get; set; } = string.Empty;

    public string OwnerId { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public List<ProjectConfigVersionRecord> Versions { get; set; } = new();
}

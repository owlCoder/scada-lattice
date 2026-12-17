namespace ScadaLattice.Infrastructure.HMI.Postgres.Entities;

public sealed class HmiScreenEntity
{
    public Guid Id { get; set; }

    public Guid ProjectId { get; set; }

    public string Name { get; set; } = string.Empty;

    public string? Description { get; set; }

    public int Width { get; set; }

    public int Height { get; set; }

    public int EditVersion { get; set; } = 1;

    public string CreatedBy { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public List<HmiScreenVersionEntity> Versions { get; set; } = new();
}

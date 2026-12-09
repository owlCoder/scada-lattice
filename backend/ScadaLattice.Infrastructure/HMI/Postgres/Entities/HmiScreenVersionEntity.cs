namespace ScadaLattice.Infrastructure.HMI.Postgres.Entities;

public sealed class HmiScreenVersionEntity
{
    public Guid Id { get; set; }

    public Guid ScreenId { get; set; }

    public int VersionNumber { get; set; }

    public string State { get; set; } = string.Empty;

    public string SchemaVersion { get; set; } = string.Empty;

    public string DefinitionJson { get; set; } = string.Empty;

    public string CreatedBy { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; }

    public string? PublishedBy { get; set; }

    public DateTimeOffset? PublishedAt { get; set; }

    public HmiScreenEntity? Screen { get; set; }
}

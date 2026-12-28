namespace ScadaLattice.Infrastructure.TagRegistry.Postgres;

/// <summary>
/// Row of the <c>tags</c> table. Enums are stored as their <c>TagTokens</c> text. Range bounds have one pair of columns
/// per type, so an integer bound is stored exactly and never through a floating point number.
/// </summary>
public sealed class TagRecord
{
    public Guid Id { get; set; }

    public Guid ProjectId { get; set; }

    public string SourceKind { get; set; } = string.Empty;

    public Guid SourceId { get; set; }

    public string Key { get; set; } = string.Empty;

    public string DataType { get; set; } = string.Empty;

    public string Access { get; set; } = string.Empty;

    public string? Unit { get; set; }

    public double? MinFloat { get; set; }

    public double? MaxFloat { get; set; }

    public long? MinInteger { get; set; }

    public long? MaxInteger { get; set; }
}

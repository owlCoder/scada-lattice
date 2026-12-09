using ScadaLattice.Domain.Datasets;

namespace ScadaLattice.DatasetTests.Support;

/// <summary>Builds valid datasets for tests; each test overrides only what it checks.</summary>
internal static class DatasetExamples
{
    public static readonly DateTimeOffset Start = new(2026, 1, 1, 10, 0, 0, TimeSpan.Zero);

    public static Dataset Create(
        Guid? id = null,
        Guid? projectId = null,
        DateTimeOffset? importedAt = null,
        IReadOnlyList<string>? columns = null,
        string timestampColumn = "timestamp",
        int rowCount = 4,
        DateTimeOffset? firstTimestamp = null,
        DateTimeOffset? lastTimestamp = null) =>
        new(
            id ?? Guid.NewGuid(),
            projectId ?? Guid.NewGuid(),
            "valid.csv",
            "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef",
            sizeBytes: 150,
            timestampColumn,
            columns ?? new[] { "timestamp", "level", "flow", "attack" },
            new[]
            {
                new ColumnMapping("timestamp", ColumnRole.Timestamp),
                new ColumnMapping("level", ColumnRole.Value, "level"),
                new ColumnMapping("attack", ColumnRole.Label)
            },
            rowCount,
            firstTimestamp ?? Start,
            lastTimestamp ?? Start.AddSeconds(3),
            importedAt ?? Start.AddDays(1));
}

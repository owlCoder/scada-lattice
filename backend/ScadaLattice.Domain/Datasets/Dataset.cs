namespace ScadaLattice.Domain.Datasets;

/// <summary>
/// A dataset that was imported into a project (SC-11). It describes the stored file and how its columns map to
/// tags; the rows themselves stay in the file and are read again when the dataset is replayed.
/// </summary>
/// <remarks>
/// A dataset always has at least one valid row, so <see cref="FirstTimestamp"/> and <see cref="LastTimestamp"/>
/// are always known. The lists are copied, so the dataset cannot change after it is created.
/// </remarks>
public sealed class Dataset
{
    public Dataset(
        Guid id,
        Guid projectId,
        string fileName,
        string sha256,
        long sizeBytes,
        string timestampColumn,
        IReadOnlyList<string> columns,
        IReadOnlyList<ColumnMapping> mappings,
        int rowCount,
        DateTimeOffset firstTimestamp,
        DateTimeOffset lastTimestamp,
        DateTimeOffset importedAt)
    {
        RequireId(id, nameof(id));
        RequireId(projectId, nameof(projectId));
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        ArgumentException.ThrowIfNullOrWhiteSpace(sha256);
        ArgumentException.ThrowIfNullOrWhiteSpace(timestampColumn);
        ArgumentNullException.ThrowIfNull(columns);
        ArgumentNullException.ThrowIfNull(mappings);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sizeBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(rowCount);

        if (!columns.Contains(timestampColumn, StringComparer.Ordinal))
        {
            throw new ArgumentException("The timestamp column must be one of the columns.", nameof(timestampColumn));
        }

        if (lastTimestamp < firstTimestamp)
        {
            throw new ArgumentException("The last timestamp cannot be earlier than the first one.", nameof(lastTimestamp));
        }

        Id = id;
        ProjectId = projectId;
        FileName = fileName;
        Sha256 = sha256;
        SizeBytes = sizeBytes;
        TimestampColumn = timestampColumn;
        Columns = Array.AsReadOnly(columns.ToArray());
        Mappings = Array.AsReadOnly(mappings.ToArray());
        RowCount = rowCount;
        FirstTimestamp = firstTimestamp;
        LastTimestamp = lastTimestamp;
        ImportedAt = importedAt;
    }

    public Guid Id { get; }

    public Guid ProjectId { get; }

    /// <summary>The name of the file as the user uploaded it.</summary>
    public string FileName { get; }

    /// <summary>SHA-256 of the stored file, as lowercase hex.</summary>
    public string Sha256 { get; }

    public long SizeBytes { get; }

    public string TimestampColumn { get; }

    /// <summary>The columns of the file, in header order.</summary>
    public IReadOnlyList<string> Columns { get; }

    public IReadOnlyList<ColumnMapping> Mappings { get; }

    /// <summary>The number of valid rows; rows reported as issues are not counted.</summary>
    public int RowCount { get; }

    public DateTimeOffset FirstTimestamp { get; }

    public DateTimeOffset LastTimestamp { get; }

    public DateTimeOffset ImportedAt { get; }

    private static void RequireId(Guid value, string name)
    {
        if (value == Guid.Empty)
        {
            throw new ArgumentException("An id is required.", name);
        }
    }
}

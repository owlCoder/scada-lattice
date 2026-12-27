using System.Globalization;
using System.Text;
using ScadaLattice.Domain.Tags;

namespace ScadaLattice.Domain.Datasets;

public sealed class DatasetMapping
{
    private static readonly Guid ValidationProjectId = new("00000000-0000-0000-0000-000000000001");
    private static readonly Guid ValidationDatasetId = new("00000000-0000-0000-0000-000000000002");

    public const int MaxColumnNameLength = 64;

    private DatasetMapping(
        string timestampColumn,
        IReadOnlyList<MappedColumn> valueColumns,
        IReadOnlyList<string> labelColumns)
    {
        TimestampColumn = timestampColumn;
        ValueColumns = valueColumns;
        LabelColumns = labelColumns;
    }

    public string TimestampColumn { get; }

    public IReadOnlyList<MappedColumn> ValueColumns { get; }

    public IReadOnlyList<string> LabelColumns { get; }

    public static DatasetMappingResult Create(IReadOnlyList<ColumnMapping> columns, IReadOnlyList<string> header)
    {
        ArgumentNullException.ThrowIfNull(columns);
        ArgumentNullException.ThrowIfNull(header);

        var issues = new List<MappingIssue>();
        var (headerCounts, unsafeColumns) = CountHeader(header, issues);
        var mappedColumns = new HashSet<string>(StringComparer.Ordinal);
        var tagKeys = new HashSet<string>(StringComparer.Ordinal);
        var timestampColumns = new List<string>();
        var valueColumns = new List<MappedColumn>();
        var labelColumns = new List<string>();

        for (var index = 0; index < columns.Count; index++)
        {
            var path = $"columns[{index}]";
            var mapping = columns[index];
            if (mapping is null)
            {
                issues.Add(Error(MappingIssueCodes.InvalidColumnMapping, null, path, "A column mapping is required."));
                continue;
            }

            if (string.IsNullOrEmpty(mapping.Column))
            {
                issues.Add(Error(MappingIssueCodes.InvalidColumnMapping, null, $"{path}.column", "Column name is required."));
                continue;
            }

            var column = mapping.Column;
            if (!mappedColumns.Add(column))
            {
                issues.Add(Error(
                    MappingIssueCodes.DuplicateColumnMapping, column, $"{path}.column", "The column is already mapped."));
                continue;
            }

            if (!IsUnsafeName(column))
            {
                CheckInHeader(column, path, headerCounts, issues);
            }
            else if (!unsafeColumns.Contains(column))
            {
                issues.Add(Error(
                    MappingIssueCodes.InvalidColumnName,
                    null,
                    $"{path}.column",
                    $"A column name must not be longer than {MaxColumnNameLength} characters or contain control or invisible characters."));
            }

            switch (mapping.Role)
            {
                case ColumnRole.Timestamp:
                    RequireNoTagFields(mapping, path, issues);
                    timestampColumns.Add(column);
                    break;

                case ColumnRole.Label:
                    RequireNoTagFields(mapping, path, issues);
                    labelColumns.Add(column);
                    break;

                case ColumnRole.Value:
                    var valueColumn = ToValueColumn(mapping, path, issues);
                    if (valueColumn is null)
                    {
                        break;
                    }

                    if (!tagKeys.Add(valueColumn.TagKey))
                    {
                        issues.Add(Error(
                            MappingIssueCodes.DuplicateTagKey, column, $"{path}.tagKey", "Another column uses the same tag key."));
                        break;
                    }

                    valueColumns.Add(valueColumn);
                    break;

                default:
                    issues.Add(Error(MappingIssueCodes.InvalidColumnMapping, column, $"{path}.role", "Unknown column role."));
                    break;
            }
        }

        if (timestampColumns.Count != 1)
        {
            issues.Add(Error(
                MappingIssueCodes.TimestampColumnRequired,
                null,
                "columns",
                timestampColumns.Count == 0
                    ? "One column must have the timestamp role."
                    : "Only one column may have the timestamp role."));
        }

        if (!columns.Any(column => column?.Role == ColumnRole.Value))
        {
            issues.Add(Error(MappingIssueCodes.ValueColumnRequired, null, "columns", "At least one column must have the value role."));
        }

        foreach (var column in headerCounts.Keys.Where(column => !mappedColumns.Contains(column)))
        {
            issues.Add(new MappingIssue(
                MappingIssueSeverity.Warning,
                MappingIssueCodes.UnmappedColumn,
                column,
                null,
                "The column is not mapped and will be ignored."));
        }

        var hasErrors = issues.Any(issue => issue.Severity == MappingIssueSeverity.Error);
        var mappingResult = hasErrors
            ? null
            : new DatasetMapping(timestampColumns[0], valueColumns.AsReadOnly(), labelColumns.AsReadOnly());

        return new DatasetMappingResult(mappingResult, issues.AsReadOnly());
    }

    // A column name from the file that is too long or has control or invisible format characters is an error
    // that names its position in the header, not the name. An empty name (a trailing comma) is only unmapped.
    private static (Dictionary<string, int> Counts, HashSet<string> Unsafe) CountHeader(
        IReadOnlyList<string> header,
        List<MappingIssue> issues)
    {
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        var unsafeColumns = new HashSet<string>(StringComparer.Ordinal);
        for (var index = 0; index < header.Count; index++)
        {
            var column = header[index];
            if (column is null)
            {
                continue;
            }

            if (IsUnsafeName(column))
            {
                unsafeColumns.Add(column);
                issues.Add(Error(
                    MappingIssueCodes.InvalidColumnName,
                    null,
                    $"header[{index}]",
                    $"A column name in the file must not be longer than {MaxColumnNameLength} characters or contain control or invisible characters."));
                continue;
            }

            counts[column] = counts.TryGetValue(column, out var count) ? count + 1 : 1;
        }

        return (counts, unsafeColumns);
    }

    private static bool IsUnsafeName(string column) =>
        column.Length > MaxColumnNameLength
        || column.EnumerateRunes().Any(r => Rune.IsControl(r) || Rune.GetUnicodeCategory(r) == UnicodeCategory.Format);

    private static void CheckInHeader(
        string column,
        string path,
        IReadOnlyDictionary<string, int> headerCounts,
        List<MappingIssue> issues)
    {
        if (!headerCounts.TryGetValue(column, out var count))
        {
            issues.Add(Error(
                MappingIssueCodes.MappedColumnMissing, column, $"{path}.column", "The file has no column with this name."));
        }
        else if (count > 1)
        {
            issues.Add(Error(
                MappingIssueCodes.AmbiguousColumn, column, $"{path}.column", "The file has more than one column with this name."));
        }
    }

    private static void RequireNoTagFields(ColumnMapping mapping, string path, List<MappingIssue> issues)
    {
        var field = mapping.TagKey is not null ? "tagKey"
            : mapping.DataType is not null ? "type"
            : mapping.Unit is not null ? "unit"
            : mapping.Min is not null ? "min"
            : mapping.Max is not null ? "max"
            : null;

        if (field is not null)
        {
            issues.Add(Error(
                MappingIssueCodes.ColumnCannotBeTag,
                mapping.Column,
                $"{path}.{field}",
                "Only a value column becomes a tag, so this column cannot have tag fields."));
        }
    }

    private static MappedColumn? ToValueColumn(ColumnMapping mapping, string path, List<MappingIssue> issues)
    {
        if (mapping.DataType is not { } dataType || !Enum.IsDefined(dataType))
        {
            issues.Add(Error(MappingIssueCodes.InvalidColumnMapping, mapping.Column, $"{path}.type", "A value column needs a tag type."));
            return null;
        }

        try
        {
            var definition = TagDefinition.Create(
                Guid.NewGuid(),
                ValidationProjectId,
                TagSourceKind.Csv,
                ValidationDatasetId,
                mapping.TagKey!,
                dataType,
                TagAccess.Read,
                mapping.Unit,
                mapping.Min,
                mapping.Max);

            return new MappedColumn(mapping.Column, definition.Key, definition.DataType, definition.Unit, definition.Range);
        }
        catch (InvalidTagKeyException exception)
        {
            issues.Add(Error(MappingIssueCodes.InvalidColumnMapping, mapping.Column, $"{path}.tagKey", exception.Message));
        }
        catch (InvalidTagDefinitionException exception)
        {
            issues.Add(Error(MappingIssueCodes.InvalidColumnMapping, mapping.Column, $"{path}.{exception.Field}", exception.Message));
        }

        return null;
    }

    private static MappingIssue Error(string code, string? column, string? field, string message) =>
        new(MappingIssueSeverity.Error, code, column, field, message);
}

public sealed record MappedColumn(
    string Column,
    string TagKey,
    TagDataType DataType,
    string? Unit,
    TagRange? Range);

public sealed record DatasetMappingResult(DatasetMapping? Mapping, IReadOnlyList<MappingIssue> Issues)
{
    public bool IsValid => Mapping is not null;

    public IEnumerable<MappingIssue> Errors => Issues.Where(issue => issue.Severity == MappingIssueSeverity.Error);

    public IEnumerable<MappingIssue> Warnings => Issues.Where(issue => issue.Severity == MappingIssueSeverity.Warning);
}
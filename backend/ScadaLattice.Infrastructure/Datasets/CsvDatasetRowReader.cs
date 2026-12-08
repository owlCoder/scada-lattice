using System.Globalization;
using CsvHelper;
using CsvHelper.Configuration;
using ScadaLattice.Application.Datasets;
using ScadaLattice.Domain.Datasets;

namespace ScadaLattice.Infrastructure.Datasets;

/// <summary>
/// Reads a comma-separated dataset with a header row using CsvHelper (SC-11).
/// Row numbers are line numbers in the file: the header is row 1, the first data row is row 2.
/// </summary>
/// <remarks>
/// A row is skipped and reported when its number of values differs from the header, when its timestamp is not
/// valid, or when its timestamp is earlier than the timestamp of the last accepted row. Equal timestamps are accepted.
/// </remarks>
public sealed class CsvDatasetRowReader : IDatasetRowReader
{
    public DatasetReadResult Read(Stream source, string timestampColumn)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentException.ThrowIfNullOrWhiteSpace(timestampColumn);

        var configuration = new CsvConfiguration(CultureInfo.InvariantCulture)
        {
            HasHeaderRecord = true,
            DetectColumnCountChanges = false,
            MissingFieldFound = null,
            BadDataFound = null,
            TrimOptions = TrimOptions.Trim
        };

        using var text = new StreamReader(source, leaveOpen: true);
        using var csv = new CsvReader(text, configuration);

        if (!csv.Read() || !csv.ReadHeader() || csv.HeaderRecord is null || csv.HeaderRecord.Length == 0)
        {
            throw new DatasetFormatException("The file has no header row.");
        }

        var columns = csv.HeaderRecord;
        if (columns.Distinct(StringComparer.Ordinal).Count() != columns.Length)
        {
            throw new DatasetFormatException("Two columns in the header have the same name.");
        }

        var timestampIndex = Array.IndexOf(columns, timestampColumn);
        if (timestampIndex < 0)
        {
            throw new DatasetFormatException("The header has no timestamp column.");
        }

        var rows = new List<DatasetRow>();
        var issues = new List<RowIssue>();
        DateTimeOffset? lastTimestamp = null;

        while (csv.Read())
        {
            long rowNumber = csv.Parser.Row;
            var values = csv.Parser.Record ?? Array.Empty<string>();

            if (values.Length != columns.Length)
            {
                issues.Add(new RowIssue(
                    rowNumber, null, RowIssueKind.ColumnCountMismatch,
                    $"The row has {values.Length} values, but the header has {columns.Length} columns."));
                continue;
            }

            if (!TimestampRules.TryParse(values[timestampIndex], out var timestamp))
            {
                issues.Add(new RowIssue(
                    rowNumber, timestampColumn, RowIssueKind.InvalidTimestamp,
                    "The timestamp is not a valid ISO 8601 date and time."));
                continue;
            }

            if (lastTimestamp is not null && timestamp < lastTimestamp.Value)
            {
                issues.Add(new RowIssue(
                    rowNumber, timestampColumn, RowIssueKind.OutOfOrder,
                    "The timestamp is earlier than the timestamp of the previous row."));
                continue;
            }

            lastTimestamp = timestamp;

            var cells = new Dictionary<string, string>(columns.Length, StringComparer.Ordinal);
            for (var index = 0; index < columns.Length; index++)
            {
                cells[columns[index]] = values[index];
            }

            rows.Add(new DatasetRow(rowNumber, timestamp, cells));
        }

        return new DatasetReadResult(columns, rows, issues);
    }
}
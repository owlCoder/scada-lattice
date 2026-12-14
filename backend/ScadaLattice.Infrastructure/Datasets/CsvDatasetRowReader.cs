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
/// <para>
/// A file is read in two ways because the two callers need different things. The import takes it whole, with the
/// rows it could not use, because its report is about the file. A replay plays a segment and must not hold the
/// rest: an HAI file is hundreds of thousands of rows of some eighty columns, and keeping all of it for every
/// replay costs gigabytes that are thrown away again. Both ways therefore walk the file through the same
/// <c>CsvCursor</c>, so the rules above are written once and a row is judged the same whichever way it is read.
/// </para>
/// </remarks>
public sealed class CsvDatasetRowReader : IDatasetRowReader
{
    public DatasetReadResult Read(Stream source, string timestampColumn)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentException.ThrowIfNullOrWhiteSpace(timestampColumn);

        using var cursor = CsvCursor.Open(source, timestampColumn);

        var rows = new List<DatasetRow>();
        var issues = new List<RowIssue>();
        DateTimeOffset? lastTimestamp = null;

        while (cursor.ReadRow(lastTimestamp, out var row, out var issue))
        {
            if (issue is not null)
            {
                issues.Add(issue);
                continue;
            }

            rows.Add(row!);
            lastTimestamp = row!.Timestamp;
        }

        return new DatasetReadResult(cursor.Columns, rows, issues);
    }

    public IEnumerable<DatasetRow> ReadRows(Stream source, string timestampColumn)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentException.ThrowIfNullOrWhiteSpace(timestampColumn);

        // The arguments are checked here and the file only once the first row is asked for, which is what an
        // iterator can promise; the enumeration itself is in the local function below.
        return StreamRows(source, timestampColumn);

        static IEnumerable<DatasetRow> StreamRows(Stream source, string timestampColumn)
        {
            using var cursor = CsvCursor.Open(source, timestampColumn);
            DateTimeOffset? lastTimestamp = null;

            while (cursor.ReadRow(lastTimestamp, out var row, out _))
            {
                if (row is null)
                {
                    continue;
                }

                lastTimestamp = row.Timestamp;

                yield return row;
            }
        }
    }

    /// <summary>
    /// One pass over a dataset file: the header it was opened with, and the rows after it read one at a time.
    /// Both ways of reading a file go through this, so a row is accepted or refused by the same rules whether the
    /// whole file is taken at once or the rows are streamed.
    /// </summary>
    private sealed class CsvCursor : IDisposable
    {
        private readonly StreamReader _text;
        private readonly CsvReader _csv;
        private readonly string _timestampColumn;
        private readonly int _timestampIndex;

        private CsvCursor(StreamReader text, CsvReader csv, string[] columns, string timestampColumn, int timestampIndex)
        {
            _text = text;
            _csv = csv;
            Columns = columns;
            _timestampColumn = timestampColumn;
            _timestampIndex = timestampIndex;
        }

        public string[] Columns { get; }

        /// <summary>Reads the header and leaves the file at its first row.</summary>
        /// <exception cref="DatasetFormatException">The file cannot be read as a dataset.</exception>
        public static CsvCursor Open(Stream source, string timestampColumn)
        {
            var configuration = new CsvConfiguration(CultureInfo.InvariantCulture)
            {
                HasHeaderRecord = true,
                DetectColumnCountChanges = false,
                MissingFieldFound = null,
                BadDataFound = null,
                TrimOptions = TrimOptions.Trim
            };

            var text = new StreamReader(source, leaveOpen: true);
            var csv = new CsvReader(text, configuration);

            try
            {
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

                return new CsvCursor(text, csv, columns, timestampColumn, timestampIndex);
            }
            catch
            {
                csv.Dispose();
                text.Dispose();
                throw;
            }
        }

        /// <summary>
        /// Reads the next line of the file and returns false at its end. A line becomes either a row or an issue,
        /// never both: <paramref name="lastTimestamp"/> is the time of the last row that was accepted, against
        /// which this one is judged for order.
        /// </summary>
        public bool ReadRow(DateTimeOffset? lastTimestamp, out DatasetRow? row, out RowIssue? issue)
        {
            row = null;
            issue = null;

            if (!_csv.Read())
            {
                return false;
            }

            long rowNumber = _csv.Parser.Row;
            var values = _csv.Parser.Record ?? Array.Empty<string>();

            if (values.Length != Columns.Length)
            {
                issue = new RowIssue(
                    rowNumber, null, RowIssueKind.ColumnCountMismatch,
                    $"The row has {values.Length} values, but the header has {Columns.Length} columns.");

                return true;
            }

            if (!TimestampRules.TryParse(values[_timestampIndex], out var timestamp))
            {
                issue = new RowIssue(
                    rowNumber, _timestampColumn, RowIssueKind.InvalidTimestamp,
                    "The timestamp is not a valid ISO 8601 date and time.");

                return true;
            }

            if (lastTimestamp is not null && timestamp < lastTimestamp.Value)
            {
                issue = new RowIssue(
                    rowNumber, _timestampColumn, RowIssueKind.OutOfOrder,
                    "The timestamp is earlier than the timestamp of the previous row.");

                return true;
            }

            var cells = new Dictionary<string, string>(Columns.Length, StringComparer.Ordinal);
            for (var index = 0; index < Columns.Length; index++)
            {
                cells[Columns[index]] = values[index];
            }

            row = new DatasetRow(rowNumber, timestamp, cells);

            return true;
        }

        public void Dispose()
        {
            _csv.Dispose();
            _text.Dispose();
        }
    }
}
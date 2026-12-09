using System.Globalization;
using System.Text;
using ScadaLattice.Application.Historian.Queries;
using ScadaLattice.Domain.Tags;

namespace ScadaLattice.Adapters.Rest.Historian;

/// <summary>
/// Writes raw tag history as CSV (RFC 4180, CRLF line ends, invariant culture). Columns cover SC-07: signal, value,
/// both times, quality and source. An empty range produces the header row only.
/// </summary>
public static class TagHistoryCsvWriter
{
    public static readonly string[] Columns =
    {
        "tag", "tagId", "value", "dataType", "unit", "quality", "simulatedAtSeconds", "receivedAt",
        "sourceKind", "sourceId", "sequence"
    };

    public static string Write(TagHistoryResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        var tags = result.Tags.ToDictionary(tag => tag.Id);

        var csv = new StringBuilder();
        AppendRow(csv, Columns);

        foreach (var reading in result.Readings)
        {
            tags.TryGetValue(reading.TagId, out var tag);
            AppendRow(csv, new[]
            {
                Text(tag?.Key ?? string.Empty),
                reading.TagId.ToString(),
                reading.Value?.ToString() ?? string.Empty,
                reading.Value is { } value ? TagTokens.ToToken(value.DataType) : tag is null ? string.Empty : TagTokens.ToToken(tag.DataType),
                Text(tag?.Unit ?? string.Empty),
                TagTokens.ToToken(reading.Quality),
                reading.SimulatedAt.TotalSeconds.ToString("R", CultureInfo.InvariantCulture),
                reading.ReceivedAt.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture),
                TagTokens.ToToken(reading.SourceKind),
                reading.SourceId.ToString(),
                reading.Sequence.ToString(CultureInfo.InvariantCulture)
            });
        }

        return csv.ToString();
    }

    private static void AppendRow(StringBuilder csv, IReadOnlyList<string> fields)
    {
        for (var index = 0; index < fields.Count; index++)
        {
            if (index > 0)
            {
                csv.Append(',');
            }

            csv.Append(Quote(fields[index]));
        }

        csv.Append("\r\n");
    }

    private static string Quote(string field) =>
        field.IndexOfAny(new[] { ',', '"', '\r', '\n' }) >= 0
            ? "\"" + field.Replace("\"", "\"\"") + "\""
            : field;

    /// <summary>
    /// Free text (tag key, unit) that starts like a spreadsheet formula gets a leading apostrophe,
    /// so opening the export in a spreadsheet cannot run it.
    /// </summary>
    private static string Text(string value) =>
        value.Length > 0 && value[0] is '=' or '+' or '-' or '@' or '\t' or '\r' ? "'" + value : value;
}
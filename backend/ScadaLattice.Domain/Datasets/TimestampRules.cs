using System.Globalization;

namespace ScadaLattice.Domain.Datasets;

/// <summary>
/// Reads the timestamp of a dataset row (SC-11). Accepts ISO 8601 date and time with a <c>T</c> or a space
/// between date and time, optional fractional seconds and an optional offset (<c>Z</c> or <c>+01:00</c>).
/// A timestamp without an offset is taken as UTC. The result is always UTC (offset +00:00).
/// </summary>
public static class TimestampRules
{
    private static readonly string[] Formats =
    {
        "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFK",
        "yyyy-MM-dd HH:mm:ss.FFFFFFFK"
    };

    /// <summary>
    /// Returns true and the UTC timestamp when <paramref name="text"/> is a valid timestamp; otherwise false.
    /// </summary>
    public static bool TryParse(string? text, out DateTimeOffset timestamp)
    {
        timestamp = default;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        if (!DateTimeOffset.TryParseExact(
                text.Trim(),
                Formats,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                out var parsed))
        {
            return false;
        }

        timestamp = parsed.ToUniversalTime();
        return true;
    }
}
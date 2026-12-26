using System.Text.Json;
using ScadaLattice.Domain.Tags;

namespace ScadaLattice.Application.Tags.Telemetry;

/// <summary>
/// Reads the telemetry message of specification 7.1, format 1.0
/// (<c>contracts/telemetry/telemetry-message.schema.json</c>). Reading is strict: unknown or repeated fields and
/// wrong JSON types are problems. Every field is read even after a problem, so a rejection can name its source.
/// </summary>
internal static class TelemetryMessageFormat
{
    public const string SchemaVersion = "1.0";

    private static readonly HashSet<string> Fields = new(StringComparer.Ordinal)
    {
        "schemaVersion", "projectId", "instanceId", "tagId", "value", "unit",
        "quality", "sequence", "simulatedAtSeconds", "receivedAt"
    };

    public static TelemetryCandidate Read(ReadOnlyMemory<byte> utf8Json)
    {
        try
        {
            using var document = JsonDocument.Parse(utf8Json);
            return Read(document.RootElement);
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        {
            // InvalidOperationException: text that is not valid Unicode, found only when a string is read.
            return new TelemetryCandidate
            {
                Problem = new(TelemetryRejectionCodes.MessageInvalid, "$", "The message is not valid JSON.")
            };
        }
    }

    private static TelemetryCandidate Read(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object)
        {
            return new TelemetryCandidate
            {
                Problem = new(TelemetryRejectionCodes.MessageInvalid, "$", "An object is required.")
            };
        }

        TelemetryProblem? problem = null;

        // The version goes first: a message of another version may differ in every other field.
        if (ReadString(root, "schemaVersion", ref problem) is { } version && version != SchemaVersion)
        {
            Report(ref problem, "schemaVersion", "The schema version is not supported.",
                TelemetryRejectionCodes.SchemaVersionUnsupported);
        }

        CheckFields(root, ref problem);
        var projectId = ReadGuid(root, "projectId", ref problem);
        var instanceId = ReadGuid(root, "instanceId", ref problem);
        var tagKey = ReadString(root, "tagId", ref problem);
        var sequence = ReadSequence(root, ref problem);
        var simulatedAt = ReadSimulatedAt(root, ref problem);
        var quality = ReadQuality(root, ref problem);
        var unit = ReadUnit(root, ref problem);
        var readValue = ReadValue(root, ref problem);

        // receivedAt is a known field, because the same structure is used for output, but its value is not read:
        // the platform sets the receive time.
        return new TelemetryCandidate
        {
            ProjectId = projectId,
            SourceId = instanceId,
            TagKey = tagKey,
            Quality = quality,
            Sequence = sequence,
            SimulatedAt = simulatedAt,
            ReadValue = readValue,
            CarriesUnit = true,
            Unit = unit,
            Problem = problem
        };
    }

    private static void CheckFields(JsonElement root, ref TelemetryProblem? problem)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var property in root.EnumerateObject())
        {
            if (!Fields.Contains(property.Name))
            {
                // The name is submitted text, so it is not repeated.
                Report(ref problem, "$", "The message has an unknown field.");
            }
            else if (!seen.Add(property.Name))
            {
                Report(ref problem, property.Name, "The field is repeated.");
            }
        }
    }

    private static string? ReadString(JsonElement root, string field, ref TelemetryProblem? problem)
    {
        if (root.TryGetProperty(field, out var element) && element.ValueKind == JsonValueKind.String)
        {
            return element.GetString();
        }

        Report(ref problem, field, "A string is required.");
        return null;
    }

    private static Guid? ReadGuid(JsonElement root, string field, ref TelemetryProblem? problem)
    {
        if (root.TryGetProperty(field, out var element)
            && element.ValueKind == JsonValueKind.String
            && Guid.TryParseExact(element.GetString(), "D", out var id))
        {
            return id;
        }

        Report(ref problem, field, "A UUID is required.");
        return null;
    }

    private static long? ReadSequence(JsonElement root, ref TelemetryProblem? problem)
    {
        if (root.TryGetProperty("sequence", out var element)
            && element.ValueKind == JsonValueKind.Number
            && element.TryGetInt64(out var sequence))
        {
            return sequence;
        }

        Report(ref problem, "sequence", "A whole number is required.");
        return null;
    }

    private static TimeSpan? ReadSimulatedAt(JsonElement root, ref TelemetryProblem? problem)
    {
        if (root.TryGetProperty("simulatedAtSeconds", out var element)
            && element.ValueKind == JsonValueKind.Number
            && element.TryGetDouble(out var seconds))
        {
            try
            {
                return TimeSpan.FromSeconds(seconds);
            }
            catch (OverflowException)
            {
                // Reported below: the number is infinite or longer than a TimeSpan.
            }
        }

        Report(ref problem, "simulatedAtSeconds", "A number of seconds is required.");
        return null;
    }

    private static TagQuality? ReadQuality(JsonElement root, ref TelemetryProblem? problem)
    {
        var token = ReadString(root, "quality", ref problem);
        if (token is null)
        {
            return null;
        }

        if (TagTokens.TryParseQuality(token, out var quality))
        {
            return quality;
        }

        Report(ref problem, "quality", "Unknown quality.", TelemetryRejectionCodes.QualityInvalid);
        return null;
    }

    private static string? ReadUnit(JsonElement root, ref TelemetryProblem? problem)
    {
        if (!root.TryGetProperty("unit", out var element) || element.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        if (element.ValueKind == JsonValueKind.String)
        {
            return element.GetString();
        }

        Report(ref problem, "unit", "A string or null is required.");
        return null;
    }

    /// <summary>Only the tag tells which type a JSON number is, so the value is read once the tag is known.</summary>
    private static Func<TagDataType, TagValue?>? ReadValue(JsonElement root, ref TelemetryProblem? problem)
    {
        if (!root.TryGetProperty("value", out var element))
        {
            Report(ref problem, "value", "The field is required; it may be null only for a BAD reading.");
            return null;
        }

        if (element.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        var value = element.Clone();
        return dataType => ToTagValue(value, dataType);
    }

    private static TagValue? ToTagValue(JsonElement value, TagDataType dataType) => dataType switch
    {
        TagDataType.Float when value.ValueKind == JsonValueKind.Number
            && value.TryGetDouble(out var number) && double.IsFinite(number) => TagValue.Float(number),
        TagDataType.Integer when value.ValueKind == JsonValueKind.Number
            && value.TryGetInt64(out var integer) => TagValue.Integer(integer),
        TagDataType.Boolean when value.ValueKind is JsonValueKind.True or JsonValueKind.False =>
            TagValue.Boolean(value.GetBoolean()),
        _ => null
    };

    /// <summary>Keeps the first problem.</summary>
    private static void Report(
        ref TelemetryProblem? problem,
        string field,
        string message,
        string code = TelemetryRejectionCodes.MessageInvalid) =>
        problem ??= new TelemetryProblem(code, field, message);
}

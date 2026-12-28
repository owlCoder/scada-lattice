using System.Text.Json;
using System.Text.Json.Serialization;
using ScadaLattice.Domain.Alarms.Enums;
using ScadaLattice.Domain.Alarms.Models;
using ScadaLattice.Domain.Tags;

namespace ScadaLattice.Infrastructure.AlarmRepository.Postgres;

/// <summary>Stable JSONB contract for conditions and activation context.</summary>
internal static class AlarmJsonCodec
{
    private const int SchemaVersion = AlarmCondition.CurrentSchemaVersion;

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        NumberHandling = JsonNumberHandling.Strict
    };

    public static string WriteCondition(AlarmCondition condition)
    {
        ArgumentNullException.ThrowIfNull(condition);
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            WriteCondition(writer, condition);
        }

        return System.Text.Encoding.UTF8.GetString(stream.ToArray());
    }

    public static AlarmCondition ReadCondition(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        RequireSchemaVersion(root);
        var kind = RequiredString(root, "kind");
        return kind switch
        {
            "threshold" => ReadThreshold(root),
            "quality" => ReadQuality(root),
            "all" => ReadComposite(root, AlarmConditionGroupOperator.All),
            "any" => ReadComposite(root, AlarmConditionGroupOperator.Any),
            _ => throw new JsonException($"Unknown alarm condition kind '{kind}'.")
        };
    }

    public static string WriteTriggerContext(IReadOnlyList<AlarmTriggerSample> samples)
    {
        ArgumentNullException.ThrowIfNull(samples);
        var readings = samples.Select(sample =>
        {
            JsonElement? value = sample.Value is null
                ? null
                : JsonSerializer.SerializeToElement(WriteTagValue(sample.Value), SerializerOptions);
            return new TriggerSampleDocument(
                sample.ProjectId,
                sample.TagId,
                sample.SourceKind.ToString().ToUpperInvariant(),
                sample.SourceId,
                sample.Value?.DataType.ToString().ToLowerInvariant(),
                value,
                sample.Quality.ToString().ToUpperInvariant(),
                sample.Sequence,
                sample.SimulatedAt.Ticks,
                sample.ReceivedAt);
        }).ToArray();
        return JsonSerializer.Serialize(new TriggerContextDocument(
            SchemaVersion,
            readings), SerializerOptions);
    }

    public static IReadOnlyList<AlarmTriggerSample> ReadTriggerContext(string json)
    {
        var document = JsonSerializer.Deserialize<TriggerContextDocument>(json, SerializerOptions)
            ?? throw new JsonException("Alarm trigger context is empty.");
        if (document.SchemaVersion != SchemaVersion || document.Readings is null)
        {
            throw new JsonException("Unsupported alarm trigger context schema version.");
        }

        return document.Readings.Select(sample =>
        {
            if (!Enum.TryParse<TagSourceKind>(sample.SourceKind, ignoreCase: true, out var sourceKind)
                || !Enum.TryParse<TagQuality>(sample.Quality, ignoreCase: true, out var quality))
            {
                throw new JsonException("Unknown source kind or quality in alarm trigger context.");
            }

            TagValue? value = null;
            if (sample.ValueType is not null)
            {
                if (!Enum.TryParse<TagDataType>(sample.ValueType, ignoreCase: true, out var dataType) || sample.Value is null)
                {
                    throw new JsonException("Invalid typed value in alarm trigger context.");
                }

                value = ReadTagValue(dataType, sample.Value.Value);
            }
            else if (sample.Value is not null)
            {
                throw new JsonException("Alarm trigger value has no declared type.");
            }

            return AlarmTriggerSample.Create(
                sample.ProjectId,
                sample.TagId,
                sourceKind,
                sample.SourceId,
                value,
                quality,
                sample.Sequence,
                TimeSpan.FromTicks(sample.SimulatedAtTicks),
                sample.ReceivedAt);
        }).ToList().AsReadOnly();
    }

    private static void WriteCondition(Utf8JsonWriter writer, AlarmCondition condition)
    {
        writer.WriteStartObject();
        writer.WriteNumber("schemaVersion", SchemaVersion);
        switch (condition)
        {
            case ThresholdAlarmCondition threshold:
                writer.WriteString("kind", "threshold");
                writer.WriteString("tagId", threshold.TagId);
                writer.WriteString("direction", threshold.Direction.ToString().ToLowerInvariant());
                writer.WriteNumber("activationThreshold", threshold.ActivationThreshold);
                writer.WriteNumber("hysteresis", threshold.Hysteresis);
                writer.WriteNumber("delayTicks", threshold.Delay.Ticks);
                break;
            case QualityAlarmCondition quality:
                writer.WriteString("kind", "quality");
                writer.WriteString("tagId", quality.TagId);
                writer.WriteStartArray("qualities");
                foreach (var item in quality.Qualities.OrderBy(value => value))
                {
                    writer.WriteStringValue(item.ToString().ToUpperInvariant());
                }

                writer.WriteEndArray();
                break;
            case CompositeAlarmCondition composite:
                writer.WriteString("kind", composite.Operator.ToString().ToLowerInvariant());
                writer.WriteStartArray("conditions");
                foreach (var child in composite.Children)
                {
                    WriteCondition(writer, child);
                }

                writer.WriteEndArray();
                break;
            default:
                throw new JsonException($"Unsupported alarm condition type '{condition.GetType().Name}'.");
        }

        writer.WriteEndObject();
    }

    private static ThresholdAlarmCondition ReadThreshold(JsonElement root)
    {
        var directionText = RequiredString(root, "direction");
        if (!Enum.TryParse<AlarmThresholdDirection>(directionText, ignoreCase: true, out var direction))
        {
            throw new JsonException("Unknown threshold direction.");
        }

        return ThresholdAlarmCondition.Create(
            RequiredGuid(root, "tagId"),
            direction,
            RequiredDouble(root, "activationThreshold"),
            RequiredDouble(root, "hysteresis"),
            TimeSpan.FromTicks(RequiredInt64(root, "delayTicks")));
    }

    private static QualityAlarmCondition ReadQuality(JsonElement root)
    {
        if (!root.TryGetProperty("qualities", out var qualities) || qualities.ValueKind != JsonValueKind.Array)
        {
            throw new JsonException("Quality condition needs a qualities array.");
        }

        var parsed = qualities.EnumerateArray().Select(item =>
        {
            if (item.ValueKind != JsonValueKind.String
                || !Enum.TryParse<TagQuality>(item.GetString(), ignoreCase: true, out var quality))
            {
                throw new JsonException("Unknown quality in condition.");
            }

            return quality;
        });
        return QualityAlarmCondition.Create(RequiredGuid(root, "tagId"), parsed);
    }

    private static CompositeAlarmCondition ReadComposite(JsonElement root, AlarmConditionGroupOperator @operator)
    {
        if (!root.TryGetProperty("conditions", out var conditions) || conditions.ValueKind != JsonValueKind.Array)
        {
            throw new JsonException("Composite condition needs a conditions array.");
        }

        return CompositeAlarmCondition.Create(
            @operator,
            conditions.EnumerateArray().Select(item => ReadCondition(item.GetRawText())));
    }

    private static void RequireSchemaVersion(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object
            || !root.TryGetProperty("schemaVersion", out var version)
            || version.ValueKind != JsonValueKind.Number
            || !version.TryGetInt32(out var parsedVersion)
            || parsedVersion != SchemaVersion)
        {
            throw new JsonException("Unsupported alarm condition schema version.");
        }
    }

    private static string RequiredString(JsonElement element, string propertyName)
    {
        if (!element.TryGetProperty(propertyName, out var property) || property.ValueKind != JsonValueKind.String)
        {
            throw new JsonException($"Missing or invalid '{propertyName}'.");
        }

        return property.GetString()!;
    }

    private static Guid RequiredGuid(JsonElement element, string propertyName) =>
        Guid.TryParse(RequiredString(element, propertyName), out var value) && value != Guid.Empty
            ? value
            : throw new JsonException($"Missing or invalid '{propertyName}'.");

    private static double RequiredDouble(JsonElement element, string propertyName) =>
        element.TryGetProperty(propertyName, out var property) && property.TryGetDouble(out var value) && double.IsFinite(value)
            ? value
            : throw new JsonException($"Missing or invalid '{propertyName}'.");

    private static long RequiredInt64(JsonElement element, string propertyName) =>
        element.TryGetProperty(propertyName, out var property) && property.TryGetInt64(out var value)
            ? value
            : throw new JsonException($"Missing or invalid '{propertyName}'.");

    private static object WriteTagValue(TagValue value) => value.DataType switch
    {
        TagDataType.Float => value.AsFloat(),
        TagDataType.Integer => value.AsInteger(),
        TagDataType.Boolean => value.AsBoolean(),
        _ => throw new JsonException("Unknown tag value type.")
    };

    private static TagValue ReadTagValue(TagDataType dataType, JsonElement value) => dataType switch
    {
        TagDataType.Float when value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var floating) => TagValue.Float(floating),
        TagDataType.Integer when value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var integer) => TagValue.Integer(integer),
        TagDataType.Boolean when value.ValueKind is JsonValueKind.True or JsonValueKind.False => TagValue.Boolean(value.GetBoolean()),
        _ => throw new JsonException("Invalid trigger sample value for its declared type.")
    };

    private sealed record TriggerContextDocument(int SchemaVersion, TriggerSampleDocument[] Readings);

    private sealed record TriggerSampleDocument(
        Guid ProjectId,
        Guid TagId,
        string SourceKind,
        Guid SourceId,
        string? ValueType,
        JsonElement? Value,
        string Quality,
        long Sequence,
        long SimulatedAtTicks,
        DateTimeOffset ReceivedAt);
}

using System.Text.Json;
using ScadaLattice.Application.ProjectTransfer;
using ScadaLattice.Domain.Tags;

namespace ScadaLattice.Application.Tags;

/// <summary>
/// Reads and writes the data of the "tags" section, format 1.0. Reading is strict: unknown or repeated properties,
/// wrong JSON types and every rule of the tag model are reported as issues with a JSON path. Messages never contain
/// submitted values. Telemetry fields such as <c>value</c> or <c>quality</c> are unknown properties.
/// </summary>
internal static class TagSectionFormat
{
    private static readonly string[] RootProperties = { "tags" };

    private static readonly string[] TagProperties =
        { "id", "sourceKind", "sourceId", "key", "type", "access", "unit", "min", "max" };

    // Lets the tag model check a definition before the destination project is known.
    private static readonly Guid ValidationProjectId = new("00000000-0000-0000-0000-000000000001");

    /// <summary>
    /// Returns the tags that pass every check and the issues of the others. A tag with an issue is left out,
    /// and a repeated identifier is returned only once.
    /// </summary>
    public static (IReadOnlyList<TagDefinition> Tags, IReadOnlyList<SectionIssue> Issues) Read(JsonElement data)
    {
        var tags = new List<TagDefinition>();
        var issues = new List<SectionIssue>();

        if (data.ValueKind != JsonValueKind.Object)
        {
            issues.Add(new SectionIssue("$", "An object is required."));
            return (tags, issues);
        }

        CheckProperties(data, "$", RootProperties, issues);
        if (!data.TryGetProperty("tags", out var array) || array.ValueKind != JsonValueKind.Array)
        {
            issues.Add(new SectionIssue("$.tags", "An array is required."));
            return (tags, issues);
        }

        var ids = new HashSet<Guid>();
        var keys = new HashSet<(Guid SourceId, string Key)>();
        var kinds = new Dictionary<Guid, TagSourceKind>();
        var index = 0;
        foreach (var element in array.EnumerateArray())
        {
            var path = $"$.tags[{index++}]";
            var tag = ReadTag(element, path, issues);
            if (tag is null)
            {
                continue;
            }

            if (!ids.Add(tag.Id))
            {
                issues.Add(new SectionIssue($"{path}.id", "Another tag in the section has the same identifier."));
                continue;
            }

            if (kinds.TryGetValue(tag.SourceId, out var kind) && kind != tag.SourceKind)
            {
                issues.Add(new SectionIssue($"{path}.sourceKind", "The source is used with another kind in the section."));
                continue;
            }

            kinds.TryAdd(tag.SourceId, tag.SourceKind);
            if (!keys.Add((tag.SourceId, tag.Key)))
            {
                issues.Add(new SectionIssue($"{path}.key", "The source already has a tag with this key."));
                continue;
            }

            tags.Add(tag);
        }

        return (tags.AsReadOnly(), issues.AsReadOnly());
    }

    /// <summary>Writes the tags in the given order. Unit and range bounds are left out when missing.</summary>
    public static JsonElement Write(IEnumerable<TagDefinition> tags)
    {
        ArgumentNullException.ThrowIfNull(tags);

        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteStartArray("tags");
            foreach (var tag in tags)
            {
                writer.WriteStartObject();
                writer.WriteString("id", tag.Id.ToString("D"));
                writer.WriteString("sourceKind", TagTokens.ToToken(tag.SourceKind));
                writer.WriteString("sourceId", tag.SourceId.ToString("D"));
                writer.WriteString("key", tag.Key);
                writer.WriteString("type", TagTokens.ToToken(tag.DataType));
                writer.WriteString("access", TagTokens.ToToken(tag.Access));
                if (tag.Unit is not null)
                {
                    writer.WriteString("unit", tag.Unit);
                }

                if (tag.Range?.Min is { } min)
                {
                    WriteBound(writer, "min", min);
                }

                if (tag.Range?.Max is { } max)
                {
                    WriteBound(writer, "max", max);
                }

                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        using var document = JsonDocument.Parse(stream.ToArray());
        return document.RootElement.Clone();
    }

    private static TagDefinition? ReadTag(JsonElement element, string path, List<SectionIssue> issues)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            issues.Add(new SectionIssue(path, "An object is required."));
            return null;
        }

        var before = issues.Count;
        CheckProperties(element, path, TagProperties, issues);
        var id = ReadGuid(element, "id", path, issues);
        var sourceKind = ReadToken<TagSourceKind>(element, "sourceKind", path, issues, TagTokens.TryParseSourceKind);
        var sourceId = ReadGuid(element, "sourceId", path, issues);
        var key = ReadString(element, "key", path, issues);
        var dataType = ReadToken<TagDataType>(element, "type", path, issues, TagTokens.TryParseDataType);
        var access = ReadToken<TagAccess>(element, "access", path, issues, TagTokens.TryParseAccess);
        var unit = ReadOptionalString(element, "unit", path, issues);
        var min = ReadOptionalBound(element, "min", path, dataType, issues);
        var max = ReadOptionalBound(element, "max", path, dataType, issues);
        if (issues.Count > before)
        {
            return null;
        }

        // Tokens parse only to defined values, so the model can fail only on id, sourceId, key, unit, min or max,
        // and its field names are the JSON property names.
        try
        {
            return TagDefinition.Create(
                id, ValidationProjectId, sourceKind!.Value, sourceId, key!, dataType!.Value, access!.Value, unit, min, max);
        }
        catch (InvalidTagKeyException exception)
        {
            issues.Add(new SectionIssue($"{path}.key", exception.Message));
        }
        catch (InvalidTagDefinitionException exception)
        {
            issues.Add(new SectionIssue($"{path}.{exception.Field}", exception.Message));
        }

        return null;
    }

    private static void WriteBound(Utf8JsonWriter writer, string property, TagValue bound)
    {
        if (bound.DataType == TagDataType.Integer)
        {
            writer.WriteNumber(property, bound.AsInteger());
        }
        else
        {
            writer.WriteNumber(property, bound.AsFloat());
        }
    }

    private static void CheckProperties(JsonElement element, string path, string[] allowed, List<SectionIssue> issues)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var property in element.EnumerateObject())
        {
            if (!allowed.Contains(property.Name, StringComparer.Ordinal))
            {
                issues.Add(new SectionIssue($"{path}.{property.Name}", "The property is not part of the tags section."));
            }
            else if (!seen.Add(property.Name))
            {
                issues.Add(new SectionIssue($"{path}.{property.Name}", "The property is repeated."));
            }
        }
    }

    private static Guid ReadGuid(JsonElement parent, string property, string path, List<SectionIssue> issues)
    {
        if (parent.TryGetProperty(property, out var element)
            && element.ValueKind == JsonValueKind.String
            && Guid.TryParseExact(element.GetString(), "D", out var value))
        {
            return value;
        }

        issues.Add(new SectionIssue($"{path}.{property}", "An identifier in the form xxxxxxxx-xxxx-xxxx-xxxx-xxxxxxxxxxxx is required."));
        return Guid.Empty;
    }

    private static string? ReadString(JsonElement parent, string property, string path, List<SectionIssue> issues)
    {
        if (parent.TryGetProperty(property, out var element) && element.ValueKind == JsonValueKind.String)
        {
            return element.GetString();
        }

        issues.Add(new SectionIssue($"{path}.{property}", "A string is required."));
        return null;
    }

    private delegate bool TokenParser<TEnum>(string? token, out TEnum value);

    private static TEnum? ReadToken<TEnum>(
        JsonElement parent,
        string property,
        string path,
        List<SectionIssue> issues,
        TokenParser<TEnum> parse)
        where TEnum : struct, Enum
    {
        if (parent.TryGetProperty(property, out var element)
            && element.ValueKind == JsonValueKind.String
            && parse(element.GetString(), out var value))
        {
            return value;
        }

        issues.Add(new SectionIssue($"{path}.{property}", "One of the allowed values is required."));
        return null;
    }

    private static string? ReadOptionalString(JsonElement parent, string property, string path, List<SectionIssue> issues)
    {
        if (!parent.TryGetProperty(property, out var element) || element.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        if (element.ValueKind == JsonValueKind.String)
        {
            return element.GetString();
        }

        issues.Add(new SectionIssue($"{path}.{property}", "A string or null is required."));
        return null;
    }

    /// <summary>
    /// Reads a range bound with the type of the tag: an integer tag reads a whole <see cref="long"/> without passing
    /// through <see cref="double"/>. A bound on a boolean tag is read as a number and then rejected by the tag model.
    /// </summary>
    private static TagValue? ReadOptionalBound(
        JsonElement parent,
        string property,
        string path,
        TagDataType? dataType,
        List<SectionIssue> issues)
    {
        if (!parent.TryGetProperty(property, out var element) || element.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        if (dataType == TagDataType.Integer)
        {
            if (element.ValueKind == JsonValueKind.Number && element.TryGetInt64(out var whole))
            {
                return TagValue.Integer(whole);
            }

            issues.Add(new SectionIssue($"{path}.{property}", "An integer or null is required."));
            return null;
        }

        if (element.ValueKind == JsonValueKind.Number && element.TryGetDouble(out var number) && double.IsFinite(number))
        {
            return TagValue.Float(number);
        }

        issues.Add(new SectionIssue($"{path}.{property}", "A finite number or null is required."));
        return null;
    }
}

using System.Text.Json;
using ScadaLattice.Domain.Datasets;
using ScadaLattice.Domain.Tags;

namespace ScadaLattice.Adapters.Rest.Datasets;

/// <summary>
/// Reads a column mapping in the format of <c>contracts/dataset-mapping/mapping.schema.json</c> (SC-11).
/// </summary>
/// <remarks>
/// Only the shape of the document is checked here: valid JSON, schema version 1.0, the known properties with the
/// JSON types the schema gives them. Whether the mapping fits the file - one timestamp column, unique tag keys,
/// ranges, columns that exist - is checked by the import against the header, which is authoritative, so a mistake
/// in the mapping is reported the same way however it arrives.
/// </remarks>
public static class DatasetMappingDocument
{
    public const string SupportedSchemaVersion = "1.0";

    private static readonly HashSet<string> ColumnProperties = new(StringComparer.Ordinal)
    {
        "column", "role", "tagKey", "type", "unit", "min", "max"
    };

    /// <summary>The column mappings of the document, in its order.</summary>
    /// <exception cref="InvalidDatasetRequestException">The document is not a mapping of schema version 1.0.</exception>
    public static IReadOnlyList<ColumnMapping> Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            throw Invalid("mapping", "The column mapping is required.");
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException)
        {
            throw Invalid("mapping", "The column mapping is not valid JSON.");
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                throw Invalid("mapping", "The column mapping must be a JSON object.");
            }

            foreach (var property in root.EnumerateObject())
            {
                if (property.Name is not ("schemaVersion" or "columns"))
                {
                    throw Invalid($"mapping.{property.Name}", "The column mapping has an unknown property.");
                }
            }

            if (!root.TryGetProperty("schemaVersion", out var version)
                || version.ValueKind != JsonValueKind.String
                || version.GetString() != SupportedSchemaVersion)
            {
                throw Invalid("mapping.schemaVersion", "The schema version of the column mapping must be 1.0.");
            }

            if (!root.TryGetProperty("columns", out var columns) || columns.ValueKind != JsonValueKind.Array)
            {
                throw Invalid("mapping.columns", "The column mapping must have a list of columns.");
            }

            var mappings = new List<ColumnMapping>();
            var index = 0;
            foreach (var column in columns.EnumerateArray())
            {
                mappings.Add(ParseColumn(column, $"mapping.columns[{index}]"));
                index++;
            }

            return mappings.AsReadOnly();
        }
    }

    private static ColumnMapping ParseColumn(JsonElement element, string path)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            throw Invalid(path, "Every column of the mapping must be a JSON object.");
        }

        foreach (var property in element.EnumerateObject())
        {
            if (!ColumnProperties.Contains(property.Name))
            {
                throw Invalid($"{path}.{property.Name}", "The column has an unknown property.");
            }
        }

        var column = RequiredString(element, "column", path);
        var role = RequiredString(element, "role", path) switch
        {
            "value" => ColumnRole.Value,
            "timestamp" => ColumnRole.Timestamp,
            "label" => ColumnRole.Label,
            _ => throw Invalid($"{path}.role", "The role must be value, timestamp or label.")
        };

        var tagKey = OptionalString(element, "tagKey", path);
        var typeToken = OptionalString(element, "type", path);
        TagDataType? dataType = typeToken switch
        {
            null => null,
            "float" => TagDataType.Float,
            "integer" => TagDataType.Integer,
            "boolean" => TagDataType.Boolean,
            _ => throw Invalid($"{path}.type", "The type must be float, integer or boolean.")
        };

        var unit = OptionalString(element, "unit", path);
        var min = OptionalBound(element, "min", path, dataType);
        var max = OptionalBound(element, "max", path, dataType);

        return new ColumnMapping(column, role, tagKey, dataType, unit, min, max);
    }

    private static string RequiredString(JsonElement element, string name, string path) =>
        OptionalString(element, name, path) ?? throw Invalid($"{path}.{name}", $"The column must have {name}.");

    private static string? OptionalString(JsonElement element, string name, string path)
    {
        if (!element.TryGetProperty(name, out var value) || value.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        if (value.ValueKind != JsonValueKind.String)
        {
            throw Invalid($"{path}.{name}", $"{name} must be a string.");
        }

        return value.GetString();
    }

    // A bound takes the type of its column. The import checks whether that type may have a range at all, so a
    // bound of a boolean or untyped column is passed on as a number and rejected there, with the mapping's code.
    private static TagValue? OptionalBound(JsonElement element, string name, string path, TagDataType? dataType)
    {
        if (!element.TryGetProperty(name, out var value) || value.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        if (value.ValueKind != JsonValueKind.Number || !value.TryGetDouble(out var number) || !double.IsFinite(number))
        {
            throw Invalid($"{path}.{name}", $"{name} must be a number.");
        }

        if (dataType == TagDataType.Integer)
        {
            // JSON Schema counts 5.0 as an integer too, so a whole number written with a decimal point is accepted.
            if (value.TryGetInt64(out var whole))
            {
                return TagValue.Integer(whole);
            }

            if (number == Math.Truncate(number) && number >= long.MinValue && number < long.MaxValue)
            {
                return TagValue.Integer((long)number);
            }

            throw Invalid($"{path}.{name}", $"{name} of an integer column must be a whole number.");
        }

        return TagValue.Float(number);
    }

    private static InvalidDatasetRequestException Invalid(string field, string message) => new(field, message);
}
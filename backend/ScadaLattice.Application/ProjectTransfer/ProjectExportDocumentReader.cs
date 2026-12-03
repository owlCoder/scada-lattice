using System.Text.Json;

namespace ScadaLattice.Application.ProjectTransfer;

/// <summary>
/// Strictly reads a project export document. Format and schema version are checked first,
/// so a file of another version is reported as unsupported rather than malformed.
/// The checksum is verified last, after the whole document is known to be well-formed.
/// </summary>
public static class ProjectExportDocumentReader
{
    public const int MaxDepth = 64;

    private static readonly string[] RootProperties = { "format", "schemaVersion", "exportedAt", "source", "sections", "checksum" };
    private static readonly string[] SourceProperties = { "projectId", "name", "configVersion" };
    private static readonly string[] SectionProperties = { "name", "version", "data" };

    public static ProjectExportDocument Read(ReadOnlyMemory<byte> utf8Json)
    {
        using var document = Parse(utf8Json);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
        {
            throw Invalid("$", "The document must be a JSON object.");
        }

        var duplicate = FindDuplicateProperty(root);
        if (duplicate is not null)
        {
            throw Invalid($"$.{duplicate}", "The property is repeated.");
        }

        if (!root.TryGetProperty("format", out var format)
            || format.ValueKind != JsonValueKind.String
            || !string.Equals(format.GetString(), ProjectExportFormat.Name, StringComparison.Ordinal))
        {
            throw Invalid("$.format", $"The value must be '{ProjectExportFormat.Name}'.");
        }

        if (!root.TryGetProperty("schemaVersion", out var version) || version.ValueKind != JsonValueKind.String)
        {
            throw Invalid("$.schemaVersion", "A schema version string is required.");
        }

        var schemaVersion = version.GetString()!;
        if (!ProjectExportFormat.SupportedSchemaVersions.Contains(schemaVersion, StringComparer.Ordinal))
        {
            throw new UnsupportedSchemaVersionException(ProjectExportFormat.SupportedSchemaVersions);
        }

        var errors = new List<ImportFormatError>();
        ReportUnknownProperties(root, "$", RootProperties, errors);
        var exportedAt = ReadExportedAt(root, errors);
        var source = ReadSource(root, errors);
        var sections = ReadSections(root, errors);
        var checksum = ReadChecksum(root, errors);

        if (errors.Count > 0)
        {
            throw new ImportFormatException(errors.AsReadOnly());
        }

        var result = new ProjectExportDocument(ProjectExportFormat.Name, schemaVersion, exportedAt, source, sections);
        if (!string.Equals(checksum, ProjectExportDocumentWriter.ComputeChecksum(result), StringComparison.Ordinal))
        {
            throw new ChecksumMismatchException();
        }

        return result;
    }

    private static string? ReadChecksum(JsonElement root, List<ImportFormatError> errors)
    {
        const int hexLength = 64;
        var prefix = ProjectExportDocumentWriter.ChecksumPrefix;
        if (root.TryGetProperty("checksum", out var element)
            && element.ValueKind == JsonValueKind.String
            && element.GetString() is { } value
            && value.Length == prefix.Length + hexLength
            && value.StartsWith(prefix, StringComparison.Ordinal)
            && value[prefix.Length..].All(character => character is (>= '0' and <= '9') or (>= 'a' and <= 'f')))
        {
            return value;
        }

        errors.Add(new ImportFormatError("$.checksum", "A checksum in the form sha256:<64 lowercase hex digits> is required."));
        return null;
    }

    private static JsonDocument Parse(ReadOnlyMemory<byte> utf8Json)
    {
        try
        {
            return JsonDocument.Parse(utf8Json, new JsonDocumentOptions { MaxDepth = MaxDepth });
        }
        catch (JsonException)
        {
            throw Invalid("$", "The file is not valid JSON or is nested too deeply.");
        }
    }

    private static DateTimeOffset ReadExportedAt(JsonElement root, List<ImportFormatError> errors)
    {
        if (root.TryGetProperty("exportedAt", out var element)
            && element.ValueKind == JsonValueKind.String
            && element.GetString() is { } text
            && (text.EndsWith('Z') || text.EndsWith("+00:00", StringComparison.Ordinal))
            && element.TryGetDateTimeOffset(out var exportedAt)
            && exportedAt.Offset == TimeSpan.Zero)
        {
            return exportedAt;
        }

        errors.Add(new ImportFormatError("$.exportedAt", "A UTC timestamp is required."));
        return default;
    }

    private static ProjectExportSource ReadSource(JsonElement root, List<ImportFormatError> errors)
    {
        const string path = "$.source";
        if (!root.TryGetProperty("source", out var source) || source.ValueKind != JsonValueKind.Object)
        {
            errors.Add(new ImportFormatError(path, "An object is required."));
            return new ProjectExportSource(Guid.Empty, string.Empty, 0);
        }

        CheckObject(source, path, SourceProperties, errors);

        var projectId = Guid.Empty;
        if (!source.TryGetProperty("projectId", out var id)
            || id.ValueKind != JsonValueKind.String
            || !id.TryGetGuid(out projectId)
            || projectId == Guid.Empty)
        {
            errors.Add(new ImportFormatError($"{path}.projectId", "A non-empty project identifier is required."));
        }

        var name = ReadRequiredString(source, "name", path, errors);

        var configVersion = 0;
        if (!source.TryGetProperty("configVersion", out var versionElement)
            || versionElement.ValueKind != JsonValueKind.Number
            || !versionElement.TryGetInt32(out configVersion)
            || configVersion < 1)
        {
            errors.Add(new ImportFormatError($"{path}.configVersion", "A configuration version of at least 1 is required."));
        }

        return new ProjectExportSource(projectId, name ?? string.Empty, configVersion);
    }

    private static IReadOnlyList<ProjectExportSection> ReadSections(JsonElement root, List<ImportFormatError> errors)
    {
        if (!root.TryGetProperty("sections", out var sections) || sections.ValueKind != JsonValueKind.Array)
        {
            errors.Add(new ImportFormatError("$.sections", "An array is required."));
            return Array.Empty<ProjectExportSection>();
        }

        var result = new List<ProjectExportSection>();
        var names = new HashSet<string>(StringComparer.Ordinal);
        var index = 0;
        foreach (var section in sections.EnumerateArray())
        {
            var path = $"$.sections[{index++}]";
            if (section.ValueKind != JsonValueKind.Object)
            {
                errors.Add(new ImportFormatError(path, "An object is required."));
                continue;
            }

            CheckObject(section, path, SectionProperties, errors);
            var name = ReadRequiredString(section, "name", path, errors);
            var version = ReadRequiredString(section, "version", path, errors);
            if (name is not null && !names.Add(name))
            {
                errors.Add(new ImportFormatError($"{path}.name", "The section name is repeated."));
            }

            if (!section.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Object)
            {
                errors.Add(new ImportFormatError($"{path}.data", "An object is required."));
                continue;
            }

            if (name is not null && version is not null)
            {
                result.Add(new ProjectExportSection(name, version, data.Clone()));
            }
        }

        return result.AsReadOnly();
    }

    private static string? ReadRequiredString(JsonElement parent, string property, string path, List<ImportFormatError> errors)
    {
        if (parent.TryGetProperty(property, out var element)
            && element.ValueKind == JsonValueKind.String
            && !string.IsNullOrWhiteSpace(element.GetString()))
        {
            return element.GetString();
        }

        errors.Add(new ImportFormatError($"{path}.{property}", "A non-empty string is required."));
        return null;
    }

    private static void CheckObject(JsonElement element, string path, string[] allowed, List<ImportFormatError> errors)
    {
        var duplicate = FindDuplicateProperty(element);
        if (duplicate is not null)
        {
            errors.Add(new ImportFormatError($"{path}.{duplicate}", "The property is repeated."));
        }

        ReportUnknownProperties(element, path, allowed, errors);
    }

    private static void ReportUnknownProperties(JsonElement element, string path, string[] allowed, List<ImportFormatError> errors)
    {
        foreach (var property in element.EnumerateObject())
        {
            if (!allowed.Contains(property.Name, StringComparer.Ordinal))
            {
                errors.Add(new ImportFormatError($"{path}.{property.Name}", "The property is not part of the format."));
            }
        }
    }

    private static string? FindDuplicateProperty(JsonElement element)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var property in element.EnumerateObject())
        {
            if (!seen.Add(property.Name))
            {
                return property.Name;
            }
        }

        return null;
    }

    private static ImportFormatException Invalid(string path, string message) =>
        new(new[] { new ImportFormatError(path, message) });
}

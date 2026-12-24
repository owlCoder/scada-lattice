using System.Text.Json;
using ScadaLattice.Application.ProjectTransfer;
using ScadaLattice.Domain.Simulators;

namespace ScadaLattice.Application.Simulators;

/// <summary>One instance as written in the section, with the JSON path it was read from.</summary>
internal sealed record InstanceEntry(
    Guid Id,
    string DefinitionId,
    string Name,
    IReadOnlyDictionary<string, double> Parameters,
    string Path);

/// <summary>
/// Reads and writes the data of the "instances" section, format 1.0. Reading is strict: unknown or repeated
/// properties and wrong JSON types are reported as issues with a JSON path. Messages never contain submitted
/// values. State, state version and simulation time are runtime data and are unknown properties here.
/// </summary>
internal static class InstanceSectionFormat
{
    private static readonly string[] RootProperties = { "instances" };

    private static readonly string[] InstanceProperties = { "id", "definitionId", "name", "parameters" };

    /// <summary>
    /// Returns the instances that pass every check and the issues of the others. An instance with an issue is
    /// left out. Whether the simulator exists and accepts the parameters is checked by the section.
    /// </summary>
    public static (IReadOnlyList<InstanceEntry> Instances, IReadOnlyList<SectionIssue> Issues) Read(JsonElement data)
    {
        var instances = new List<InstanceEntry>();
        var issues = new List<SectionIssue>();

        if (data.ValueKind != JsonValueKind.Object)
        {
            issues.Add(new SectionIssue("$", "An object is required."));
            return (instances, issues);
        }

        CheckProperties(data, "$", RootProperties, issues);
        if (!data.TryGetProperty("instances", out var array) || array.ValueKind != JsonValueKind.Array)
        {
            issues.Add(new SectionIssue("$.instances", "An array is required."));
            return (instances, issues);
        }

        var ids = new HashSet<Guid>();
        var names = new HashSet<string>(StringComparer.Ordinal);
        var index = 0;
        foreach (var element in array.EnumerateArray())
        {
            var path = $"$.instances[{index++}]";
            var instance = ReadInstance(element, path, issues);
            if (instance is null)
            {
                continue;
            }

            if (!ids.Add(instance.Id))
            {
                issues.Add(new SectionIssue($"{path}.id", "Another instance in the section has the same identifier."));
                continue;
            }

            if (!names.Add(instance.Name))
            {
                issues.Add(new SectionIssue($"{path}.name", "Another instance in the section has the same name."));
                continue;
            }

            instances.Add(instance);
        }

        return (instances.AsReadOnly(), issues.AsReadOnly());
    }

    /// <summary>Writes the instances in the given order, with parameters ordered by name.</summary>
    public static JsonElement Write(IEnumerable<SimulatorInstance> instances)
    {
        ArgumentNullException.ThrowIfNull(instances);

        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteStartArray("instances");
            foreach (var instance in instances)
            {
                writer.WriteStartObject();
                writer.WriteString("id", instance.Id.ToString("D"));
                writer.WriteString("definitionId", instance.DefinitionId);
                writer.WriteString("name", instance.Name);
                writer.WriteStartObject("parameters");
                foreach (var (key, value) in instance.Parameters.OrderBy(pair => pair.Key, StringComparer.Ordinal))
                {
                    writer.WriteNumber(key, value);
                }

                writer.WriteEndObject();
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        using var document = JsonDocument.Parse(stream.ToArray());
        return document.RootElement.Clone();
    }

    private static InstanceEntry? ReadInstance(JsonElement element, string path, List<SectionIssue> issues)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            issues.Add(new SectionIssue(path, "An object is required."));
            return null;
        }

        var before = issues.Count;
        CheckProperties(element, path, InstanceProperties, issues);
        var id = ReadId(element, path, issues);
        var definitionId = ReadDefinitionId(element, path, issues);
        var name = ReadName(element, path, issues);
        var parameters = ReadParameters(element, path, issues);

        return issues.Count > before
            ? null
            : new InstanceEntry(id, definitionId!, name!, parameters!, path);
    }

    private static void CheckProperties(JsonElement element, string path, string[] allowed, List<SectionIssue> issues)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var property in element.EnumerateObject())
        {
            if (!allowed.Contains(property.Name, StringComparer.Ordinal))
            {
                issues.Add(new SectionIssue($"{path}.{property.Name}", "The property is not part of the instances section."));
            }
            else if (!seen.Add(property.Name))
            {
                issues.Add(new SectionIssue($"{path}.{property.Name}", "The property is repeated."));
            }
        }
    }

    private static Guid ReadId(JsonElement parent, string path, List<SectionIssue> issues)
    {
        if (parent.TryGetProperty("id", out var element)
            && element.ValueKind == JsonValueKind.String
            && Guid.TryParseExact(element.GetString(), "D", out var value)
            && value != Guid.Empty)
        {
            return value;
        }

        issues.Add(new SectionIssue($"{path}.id", "A non-empty identifier in the form xxxxxxxx-xxxx-xxxx-xxxx-xxxxxxxxxxxx is required."));
        return Guid.Empty;
    }

    private static string? ReadDefinitionId(JsonElement parent, string path, List<SectionIssue> issues)
    {
        if (parent.TryGetProperty("definitionId", out var element)
            && element.ValueKind == JsonValueKind.String
            && !string.IsNullOrEmpty(element.GetString()))
        {
            return element.GetString();
        }

        issues.Add(new SectionIssue($"{path}.definitionId", "A non-empty string is required."));
        return null;
    }

    private static string? ReadName(JsonElement parent, string path, List<SectionIssue> issues)
    {
        if (!parent.TryGetProperty("name", out var element) || element.ValueKind != JsonValueKind.String)
        {
            issues.Add(new SectionIssue($"{path}.name", "A string is required."));
            return null;
        }

        // The same name rules as registration.
        try
        {
            return SimulatorInstance.NormalizeName(element.GetString());
        }
        catch (InvalidInstanceException exception)
        {
            issues.Add(new SectionIssue($"{path}.name", exception.Message));
            return null;
        }
    }

    private static IReadOnlyDictionary<string, double>? ReadParameters(
        JsonElement parent,
        string path,
        List<SectionIssue> issues)
    {
        if (!parent.TryGetProperty("parameters", out var element) || element.ValueKind != JsonValueKind.Object)
        {
            issues.Add(new SectionIssue($"{path}.parameters", "An object is required."));
            return null;
        }

        var before = issues.Count;
        var parameters = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var property in element.EnumerateObject())
        {
            var propertyPath = $"{path}.parameters.{property.Name}";
            if (property.Value.ValueKind != JsonValueKind.Number
                || !property.Value.TryGetDouble(out var number)
                || !double.IsFinite(number))
            {
                issues.Add(new SectionIssue(propertyPath, "A finite number is required."));
            }
            else if (!parameters.TryAdd(property.Name, number))
            {
                issues.Add(new SectionIssue(propertyPath, "The property is repeated."));
            }
        }

        return issues.Count > before ? null : parameters;
    }
}
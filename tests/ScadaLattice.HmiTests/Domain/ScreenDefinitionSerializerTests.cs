using System.Reflection;
using System.Text.Json;
using ScadaLattice.Domain.HMI;
using ScadaLattice.Domain.HMI.Exceptions;

namespace ScadaLattice.HmiTests.Domain;

public sealed class ScreenDefinitionSerializerTests
{
    private static readonly ScreenDefinitionSerializer Serializer = new();

    [Fact]
    public void Example_json_round_trips_semantically()
    {
        const string json = """
        {
          "schemaVersion": "1.0",
          "elements": [
            {
              "elementId": "pump-1",
              "kind": "pump",
              "x": 100, "y": 200, "w": 80, "h": 80,
              "properties": {"label": "P-01"},
              "futureMetadata": {"vendor": "example"},
              "bindings": [
                {
                  "property": "fillColor",
                  "instanceId": "11111111-1111-1111-1111-111111111111",
                  "tagId": "22222222-2222-2222-2222-222222222222",
                  "mapping": {"true": "#2e9e4f", "false": "#9aa0a6"}
                }
              ],
              "command": {"instanceId": "tank-01", "commandId": "set_pump"}
            },
            {
              "elementId": "level-indicator",
              "kind": "numeric-display",
              "x": 300, "y": 120, "w": 120, "h": 40,
              "properties": {},
              "bindings": [
                {
                  "property": "displayValue",
                  "instanceId": "11111111-1111-1111-1111-111111111111",
                  "tagId": "33333333-3333-3333-3333-333333333333",
                  "format": {"decimals": 1, "suffix": "%"}
                }
              ]
            }
          ]
        }
        """;

        var definition = Serializer.Deserialize(json);
        var serialized = Serializer.Serialize(definition);
        using var before = JsonDocument.Parse(json);
        using var after = JsonDocument.Parse(serialized);

        Assert.True(JsonElementEquals(before.RootElement, after.RootElement));
        Assert.Equal("pump-1", definition.Elements[0].ElementId);
        Assert.Equal("P-01", definition.Elements[0].Properties["label"].GetString());
        Assert.Equal(1, definition.Elements[1].Bindings[0].Format!.Decimals);
    }

    [Fact]
    public void Element_without_bindings_or_command_uses_empty_list_and_null_command()
    {
        const string json = """
        {
          "schemaVersion": "1.0",
          "elements": [
            {
              "elementId": "label-1",
              "kind": "label",
              "x": 10,
              "y": 20,
              "w": 100,
              "h": 30,
              "properties": {}
            }
          ]
        }
        """;

        var definition = Serializer.Deserialize(json);

        Assert.Empty(definition.Elements[0].Bindings);
        Assert.Null(definition.Elements[0].Command);
    }

    [Fact]
    public void Unsupported_schema_version_throws_controlled_exception()
    {
        Assert.Throws<UnsupportedSchemaVersionException>(() =>
            Serializer.Deserialize("""{"schemaVersion":"2.0","elements":[]}"""));
    }

    [Fact]
    public void Unsupported_schema_version_cannot_be_serialized()
    {
        Assert.Throws<UnsupportedSchemaVersionException>(() =>
            Serializer.Serialize(new ScreenDefinition { SchemaVersion = "2.0" }));
    }

    [Fact]
    public void Invalid_json_throws_controlled_exception()
    {
        Assert.Throws<InvalidScreenDefinitionJsonException>(() =>
            Serializer.Deserialize("{not-json"));
        Assert.Throws<InvalidScreenDefinitionJsonException>(() =>
            Serializer.Deserialize("[]"));
    }

    [Fact]
    public void Domain_project_has_no_infrastructure_references()
    {
        var testAssembly = typeof(ScreenDefinitionSerializerTests).Assembly;
        var solutionDirectory = FindSolutionDirectory(testAssembly.Location);
        var domainProject = Path.Combine(solutionDirectory, "backend", "ScadaLattice.Domain", "ScadaLattice.Domain.csproj");
        var projectText = File.ReadAllText(domainProject);

        Assert.DoesNotContain("Microsoft.EntityFrameworkCore", projectText, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Npgsql", projectText, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Microsoft.AspNetCore", projectText, StringComparison.OrdinalIgnoreCase);
    }

    private static string FindSolutionDirectory(string startPath)
    {
        var directory = new DirectoryInfo(Path.GetDirectoryName(startPath) ?? startPath);
        while (directory is not null)
        {
            if (Directory.Exists(Path.Combine(directory.FullName, "backend"))
                && File.Exists(Path.Combine(directory.FullName, "backend", "ScadaLattice.sln")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("Could not locate the SCADALattice repository root.");
    }

    private static bool JsonElementEquals(JsonElement left, JsonElement right)
    {
        if (left.ValueKind != right.ValueKind)
        {
            return false;
        }

        switch (left.ValueKind)
        {
            case JsonValueKind.Object:
                var leftProperties = left.EnumerateObject().ToDictionary(property => property.Name, property => property.Value);
                var rightProperties = right.EnumerateObject().ToDictionary(property => property.Name, property => property.Value);
                return leftProperties.Count == rightProperties.Count
                    && leftProperties.All(property =>
                        rightProperties.TryGetValue(property.Key, out var value)
                        && JsonElementEquals(property.Value, value));
            case JsonValueKind.Array:
                var leftArray = left.EnumerateArray().ToArray();
                var rightArray = right.EnumerateArray().ToArray();
                return leftArray.Length == rightArray.Length
                    && leftArray.Zip(rightArray).All(pair => JsonElementEquals(pair.First, pair.Second));
            case JsonValueKind.String:
                return left.GetString() == right.GetString();
            case JsonValueKind.Number:
                return left.GetRawText() == right.GetRawText();
            case JsonValueKind.True:
            case JsonValueKind.False:
            case JsonValueKind.Null:
                return true;
            default:
                return false;
        }
    }
}

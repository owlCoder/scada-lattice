using System.Text.Json;
using ScadaLattice.Application.ProjectTransfer;

namespace ScadaLattice.ProjectTests.ProjectTransfer;

public sealed class ProjectExportContractTests
{
    private static readonly string ContractDirectory = Path.Combine(FindRepositoryRoot(), "contracts", "project-export");

    [Fact]
    public void The_valid_example_is_accepted_by_the_reader()
    {
        var document = ProjectExportDocumentReader.Read(File.ReadAllBytes(Example("project-export.valid.json")));

        Assert.Equal(ProjectExportFormat.Name, document.Format);
        Assert.Equal(ProjectExportFormat.CurrentSchemaVersion, document.SchemaVersion);
    }

    [Fact]
    public void The_unsupported_version_example_is_rejected_as_unsupported()
    {
        Assert.Throws<UnsupportedSchemaVersionException>(() =>
            ProjectExportDocumentReader.Read(File.ReadAllBytes(Example("project-export.unsupported-version.json"))));
    }

    [Fact]
    public void The_schema_matches_the_format_constants_and_required_fields()
    {
        using var schema = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(ContractDirectory, "project-export.schema.json")));
        var root = schema.RootElement;
        var properties = root.GetProperty("properties");

        Assert.Equal(ProjectExportFormat.Name, properties.GetProperty("format").GetProperty("const").GetString());
        Assert.Equal(
            ProjectExportFormat.CurrentSchemaVersion,
            properties.GetProperty("schemaVersion").GetProperty("const").GetString());
        Assert.Equal(
            new[] { "format", "schemaVersion", "exportedAt", "source", "sections", "checksum" },
            Strings(root.GetProperty("required")));
        Assert.Equal(
            new[] { "projectId", "name", "configVersion" },
            Strings(properties.GetProperty("source").GetProperty("required")));
        Assert.Equal(
            new[] { "name", "version", "data" },
            Strings(properties.GetProperty("sections").GetProperty("items").GetProperty("required")));
        Assert.False(root.GetProperty("additionalProperties").GetBoolean());
    }

    private static string Example(string name) => Path.Combine(ContractDirectory, "examples", name);

    private static IEnumerable<string?> Strings(JsonElement array) => array.EnumerateArray().Select(item => item.GetString());

    private static string FindRepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (Directory.Exists(Path.Combine(directory.FullName, "contracts"))
                && Directory.Exists(Path.Combine(directory.FullName, "backend")))
            {
                return directory.FullName;
            }
        }

        throw new DirectoryNotFoundException("Repository root with the contracts directory was not found.");
    }
}

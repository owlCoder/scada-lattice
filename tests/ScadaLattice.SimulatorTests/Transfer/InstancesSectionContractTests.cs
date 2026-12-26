using System.Text.Json;
using ScadaLattice.Application.ProjectTransfer;
using ScadaLattice.Application.Simulators;
using ScadaLattice.Infrastructure.SimulatorRegistry;
using ScadaLattice.Simulators.Tank;

namespace ScadaLattice.SimulatorTests.Transfer;

/// <summary>
/// Keeps contracts/project-export/sections/instances.schema.json and its example in step with the section code.
/// </summary>
public class InstancesSectionContractTests
{
    private static readonly string SectionsDirectory =
        Path.Combine(FindRepositoryRoot(), "contracts", "project-export", "sections");

    [Fact]
    public async Task ValidExample_IsDescribedWithoutIssues_AndImports()
    {
        using var example = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(SectionsDirectory, "examples", "instances.valid.json")));
        var instances = new InMemorySimulatorInstanceRepository();
        var section = new InstancesConfigSection(instances, new SimulatorCatalog(new[] { new TankModelFactory() }));
        var projectId = Guid.NewGuid();

        var manifest = section.Describe(example.RootElement);
        await section.ImportAsync(projectId, example.RootElement, new IdMap());

        Assert.Empty(manifest.Issues);
        Assert.Equal(example.RootElement.GetProperty("instances").GetArrayLength(), manifest.DeclaredIds.Count);
        Assert.Equal(manifest.DeclaredIds.Count, (await instances.ListAsync(projectId)).Count);
    }

    [Fact]
    public void Schema_MatchesTheSectionFields()
    {
        using var schema = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(SectionsDirectory, "instances.schema.json")));
        var root = schema.RootElement;
        var instance = root.GetProperty("$defs").GetProperty("instance");
        var fields = new[] { "id", "definitionId", "name", "parameters" };

        Assert.Equal("https://json-schema.org/draft/2020-12/schema", root.GetProperty("$schema").GetString());
        Assert.False(root.GetProperty("additionalProperties").GetBoolean());
        Assert.Equal(new[] { "instances" }, Strings(root.GetProperty("required")));
        Assert.False(instance.GetProperty("additionalProperties").GetBoolean());
        Assert.Equal(fields, instance.GetProperty("properties").EnumerateObject().Select(property => property.Name));
        Assert.Equal(fields, Strings(instance.GetProperty("required")));
    }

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
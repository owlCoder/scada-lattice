using System.Text.Json;
using ScadaLattice.Application.ProjectTransfer;
using ScadaLattice.Application.Simulators;
using ScadaLattice.Application.Tags;
using ScadaLattice.Domain.Simulators;
using ScadaLattice.Infrastructure.SimulatorRegistry;
using ScadaLattice.Simulators.Tank;

namespace ScadaLattice.SimulatorTests.Transfer;

public class InstancesConfigSectionTests
{
    private const string FirstId = "a1a1a1a1-0000-4000-8000-00000000000a";
    private const string SecondId = "b2b2b2b2-0000-4000-8000-00000000000b";
    private const string TankParameters =
        """{ "capacityM3": 10, "initialM3": 4, "inflowM3PerS": 0.1, "outflowM3PerS": 0.05 }""";

    private readonly InMemorySimulatorInstanceRepository _instances = new();
    private readonly InstancesConfigSection _section;
    private readonly Guid _projectId = Guid.NewGuid();

    public InstancesConfigSectionTests()
    {
        _section = new InstancesConfigSection(_instances, new SimulatorCatalog(new[] { new TankModelFactory() }));
    }

    [Fact]
    public void Section_UsesTheInstanceKindOfTheTagsSection()
    {
        Assert.Equal("instances", _section.Name);
        Assert.Equal("1.0", _section.Version);
        Assert.Equal(TagsConfigSection.InstanceKind, InstancesConfigSection.InstanceKind);
    }

    [Fact]
    public async Task Export_WritesTheInstancesOfThatProjectOnly()
    {
        var first = await Add(_projectId, "tank-01", capacity: 10);
        var second = await Add(_projectId, "tank-02", capacity: 20);
        await Add(Guid.NewGuid(), "tank-03", capacity: 30);

        var data = await _section.ExportAsync(_projectId);

        var exported = data.GetProperty("instances").EnumerateArray().ToList();
        Assert.Equal(new[] { first.Id.ToString("D"), second.Id.ToString("D") }, exported.Select(item => item.GetProperty("id").GetString()));
        Assert.Equal("tank-model", exported[0].GetProperty("definitionId").GetString());
        Assert.Equal("tank-01", exported[0].GetProperty("name").GetString());
        Assert.Equal(20, exported[1].GetProperty("parameters").GetProperty(TankModelFactory.CapacityM3).GetDouble());
    }

    [Fact]
    public async Task Export_LeavesOutRuntimeState()
    {
        await Add(_projectId, "tank-01", capacity: 10);

        var data = await _section.ExportAsync(_projectId);

        var properties = data.GetProperty("instances")[0].EnumerateObject().Select(property => property.Name);
        Assert.Equal(new[] { "id", "definitionId", "name", "parameters" }, properties);
    }

    [Fact]
    public async Task ExportedData_IsDescribedWithoutIssues()
    {
        var first = await Add(_projectId, "tank-01", capacity: 10);
        var second = await Add(_projectId, "tank-02", capacity: 20);

        var manifest = _section.Describe(await _section.ExportAsync(_projectId));

        Assert.Empty(manifest.Issues);
        Assert.Empty(manifest.References);
        Assert.Empty(manifest.ProjectReferences);
        Assert.Equal(
            new[]
            {
                new ConfigReference("instance", first.Id.ToString("D")),
                new ConfigReference("instance", second.Id.ToString("D"))
            },
            manifest.DeclaredIds);
    }

    [Fact]
    public void EmptySection_IsValid()
    {
        var manifest = _section.Describe(Json("""{ "instances": [] }"""));

        Assert.Empty(manifest.Issues);
        Assert.Empty(manifest.DeclaredIds);
    }

    [Theory]
    [InlineData("""[]""", "$")]
    [InlineData("""{ }""", "$.instances")]
    [InlineData("""{ "instances": [], "tags": [] }""", "$.tags")]
    [InlineData("""{ "instances": [ 5 ] }""", "$.instances[0]")]
    public void WrongShape_IsReportedWithItsPath(string json, string expectedPath)
    {
        var manifest = _section.Describe(Json(json));

        Assert.Contains(manifest.Issues, issue => issue.Path == expectedPath);
        Assert.Empty(manifest.DeclaredIds);
    }

    [Theory]
    [InlineData(""" "id": "not-a-guid", "definitionId": "tank-model", "name": "tank-01", "parameters": PARAMETERS """, "id")]
    [InlineData(""" "id": "00000000-0000-0000-0000-000000000000", "definitionId": "tank-model", "name": "tank-01", "parameters": PARAMETERS """, "id")]
    [InlineData(""" "definitionId": "tank-model", "name": "tank-01", "parameters": PARAMETERS """, "id")]
    [InlineData(""" "id": "ID", "definitionId": "", "name": "tank-01", "parameters": PARAMETERS """, "definitionId")]
    [InlineData(""" "id": "ID", "definitionId": "conveyor-model", "name": "tank-01", "parameters": PARAMETERS """, "definitionId")]
    [InlineData(""" "id": "ID", "definitionId": "tank-model", "name": "   ", "parameters": PARAMETERS """, "name")]
    [InlineData(""" "id": "ID", "definitionId": "tank-model", "name": 7, "parameters": PARAMETERS """, "name")]
    [InlineData(""" "id": "ID", "definitionId": "tank-model", "name": "tank-01" """, "parameters")]
    [InlineData(""" "id": "ID", "definitionId": "tank-model", "name": "tank-01", "parameters": { "capacityM3": 10 } """, "parameters.initialM3")]
    [InlineData(""" "id": "ID", "definitionId": "tank-model", "name": "tank-01", "parameters": { "capacityM3": "big", "initialM3": 4, "inflowM3PerS": 0.1, "outflowM3PerS": 0.05 } """, "parameters.capacityM3")]
    [InlineData(""" "id": "ID", "definitionId": "tank-model", "name": "tank-01", "parameters": { "capacityM3": 10, "initialM3": 50, "inflowM3PerS": 0.1, "outflowM3PerS": 0.05 } """, "parameters.initialM3")]
    [InlineData(""" "id": "ID", "definitionId": "tank-model", "name": "tank-01", "parameters": { "capacityM3": 10, "initialM3": 4, "inflowM3PerS": 0.1, "outflowM3PerS": 0.05, "color": 1 } """, "parameters")]
    [InlineData(""" "id": "ID", "definitionId": "tank-model", "name": "tank-01", "parameters": PARAMETERS, "state": "RUNNING" """, "state")]
    [InlineData(""" "id": "ID", "definitionId": "tank-model", "name": "tank-01", "name": "tank-02", "parameters": PARAMETERS """, "name")]
    public void InvalidInstance_IsReportedWithItsPath_AndNotDeclared(string properties, string expectedField)
    {
        var instance = "{" + properties.Replace("PARAMETERS", TankParameters).Replace("\"ID\"", $"\"{FirstId}\"") + "}";

        var manifest = _section.Describe(Json($$"""{ "instances": [ {{instance}} ] }"""));

        Assert.Contains(manifest.Issues, issue => issue.Path == "$.instances[0]." + expectedField);
        Assert.Empty(manifest.DeclaredIds);
    }

    [Fact]
    public void RepeatedIdOrName_IsReportedOnTheSecondInstance()
    {
        var sameId = _section.Describe(Json(Section(Instance(FirstId, "tank-01"), Instance(FirstId, "tank-02"))));
        var sameName = _section.Describe(Json(Section(Instance(FirstId, "tank-01"), Instance(SecondId, "tank-01"))));

        Assert.Equal("$.instances[1].id", Assert.Single(sameId.Issues).Path);
        Assert.Equal("$.instances[1].name", Assert.Single(sameName.Issues).Path);
    }

    [Fact]
    public void IssueMessages_DoNotRepeatSubmittedValues()
    {
        var manifest = _section.Describe(Json(Section(
            Instance(FirstId, "tank-01").Replace("tank-model", "secret-model"),
            Instance(SecondId, "tank-02").Replace("\"capacityM3\": 10", "\"capacityM3\": -777"))));

        Assert.Equal(2, manifest.Issues.Count);
        Assert.DoesNotContain(manifest.Issues, issue => issue.Message.Contains("secret-model") || issue.Message.Contains("777"));
    }

    [Fact]
    public async Task Import_CreatesReadyInstancesUnderNewIds_InTheDestinationProject()
    {
        var idMap = new IdMap();
        var data = Json(Section(Instance(FirstId, "tank-01"), Instance(SecondId, "tank-02")));

        await _section.ImportAsync(_projectId, data, idMap);

        var imported = await _instances.ListAsync(_projectId);
        Assert.Equal(new[] { "tank-01", "tank-02" }, imported.Select(instance => instance.Name));
        Assert.Equal(idMap.Map("instance", Guid.Parse(FirstId)), imported[0].Id);
        Assert.Equal(idMap.Map("instance", Guid.Parse(SecondId)), imported[1].Id);
        Assert.NotEqual(Guid.Parse(FirstId), imported[0].Id);
        Assert.All(imported, instance =>
        {
            Assert.Equal(_projectId, instance.ProjectId);
            Assert.Equal("tank-model", instance.DefinitionId);
            Assert.Equal(InstanceState.Ready, instance.State);
            Assert.Equal(SimulatorInstance.InitialStateVersion, instance.StateVersion);
            Assert.Equal(TimeSpan.Zero, instance.SimulatedAt);
            Assert.Equal(10, instance.Parameters[TankModelFactory.CapacityM3]);
        });
    }

    [Fact]
    public async Task Import_OfDataWithIssues_IsRefused_AndStoresNothing()
    {
        var data = Json(Section(Instance(FirstId, "tank-01"), Instance(SecondId, "tank-01")));

        await Assert.ThrowsAsync<InvalidOperationException>(() => _section.ImportAsync(_projectId, data, new IdMap()));

        Assert.Empty(await _instances.ListAsync(_projectId));
    }

    private async Task<SimulatorInstance> Add(Guid projectId, string name, double capacity)
    {
        var parameters = new Dictionary<string, double>
        {
            [TankModelFactory.CapacityM3] = capacity,
            [TankModelFactory.InitialM3] = 4,
            [TankModelFactory.InflowM3PerS] = 0.1,
            [TankModelFactory.OutflowM3PerS] = 0.05
        };
        var instance = SimulatorInstance.CreateReady(Guid.NewGuid(), projectId, "tank-model", name, parameters);
        await _instances.AddAsync(instance);
        return instance;
    }

    private static string Instance(string id, string name) =>
        $$"""{ "id": "{{id}}", "definitionId": "tank-model", "name": "{{name}}", "parameters": {{TankParameters}} }""";

    private static string Section(params string[] instances) =>
        $$"""{ "instances": [ {{string.Join(", ", instances)}} ] }""";

    private static JsonElement Json(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }
}
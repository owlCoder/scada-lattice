using System.Reflection;
using System.Text.Json;
using ScadaLattice.Application.Simulators.Lifecycle;
using ScadaLattice.Infrastructure.SimulationTelemetry;
using ScadaLattice.Simulators.Sdk;
using ScadaLattice.Simulators.Tank;

namespace ScadaLattice.LifecycleTests.Telemetry;

/// <summary>
/// Keeps contracts/telemetry/simulation-step.schema.json and its example in step with <see cref="SimulationStepOutput"/>
/// and with the reference tank scenario.
/// </summary>
public sealed class SimulationStepContractTests
{
    private static readonly string ContractsDirectory = Path.Combine(FindRepositoryRoot(), "contracts");
    private static readonly string TelemetryDirectory = Path.Combine(ContractsDirectory, "telemetry");

    // JSON field of the step message -> property of SimulationStepOutput; schemaVersion exists only in JSON.
    private static readonly IReadOnlyDictionary<string, string> StepFields = new Dictionary<string, string>
    {
        ["projectId"] = nameof(SimulationStepOutput.ProjectId),
        ["instanceId"] = nameof(SimulationStepOutput.InstanceId),
        ["sequence"] = nameof(SimulationStepOutput.Sequence),
        ["simulatedAtSeconds"] = nameof(SimulationStepOutput.SimulatedAt),
        ["samples"] = nameof(SimulationStepOutput.Samples)
    };

    private static readonly IReadOnlyDictionary<string, string> SampleFields = new Dictionary<string, string>
    {
        ["tagId"] = nameof(TagSample.TagId),
        ["value"] = nameof(TagSample.Value)
    };

    [Fact]
    public void Schema_HasOneFieldForEveryStepOutputProperty()
    {
        using var schema = ReadJson(TelemetryDirectory, "simulation-step.schema.json");
        var root = schema.RootElement;
        var fields = root.GetProperty("properties").EnumerateObject().Select(property => property.Name).ToArray();

        Assert.Equal("https://json-schema.org/draft/2020-12/schema", root.GetProperty("$schema").GetString());
        Assert.False(root.GetProperty("additionalProperties").GetBoolean());
        Assert.Equal(new[] { "schemaVersion" }.Concat(StepFields.Keys).Order(), fields.Order());
        Assert.Equal(fields.Order(), Strings(root.GetProperty("required")).Order());
        Assert.Equal(PropertyNames<SimulationStepOutput>(), StepFields.Values.Order());
    }

    [Fact]
    public void Schema_HasOneSampleFieldForEveryTagSampleProperty()
    {
        using var schema = ReadJson(TelemetryDirectory, "simulation-step.schema.json");
        var sample = schema.RootElement.GetProperty("$defs").GetProperty("sample");

        Assert.False(sample.GetProperty("additionalProperties").GetBoolean());
        Assert.Equal(SampleFields.Keys.Order(), sample.GetProperty("properties").EnumerateObject().Select(p => p.Name).Order());
        Assert.Equal(SampleFields.Keys.Order(), Strings(sample.GetProperty("required")).Order());
        Assert.Equal(PropertyNames<TagSample>(), SampleFields.Values.Order());
    }

    [Fact]
    public void Schema_UsesTheSameTagKeyPatternAsTheSimulatorManifest()
    {
        using var telemetry = ReadJson(TelemetryDirectory, "simulation-step.schema.json");
        using var manifest = ReadJson(Path.Combine(ContractsDirectory, "simulator-manifest"), "manifest.schema.json");

        Assert.Equal(KeyPattern(manifest), KeyPattern(telemetry));
        Assert.Matches(KeyPattern(telemetry), TankModelFactory.LevelTag);
        Assert.Matches(KeyPattern(telemetry), TankModelFactory.PumpEnabledTag);
    }

    [Fact]
    public async Task Example_IsAcceptedAsAStepOutput()
    {
        var step = ReadExample();
        var publisher = new InMemoryTelemetryPublisher();

        await publisher.PublishAsync(step);

        Assert.Same(step, publisher.GetLatest(step.ProjectId, step.InstanceId));
    }

    [Fact]
    public void Example_MatchesTwentyStepsOfTheReferenceTank()
    {
        var step = ReadExample();
        var model = new TankModelFactory().Create(new Dictionary<string, double>
        {
            [TankModelFactory.CapacityM3] = 10,
            [TankModelFactory.InitialM3] = 4,
            [TankModelFactory.InflowM3PerS] = 0.1,
            [TankModelFactory.OutflowM3PerS] = 0.05
        });

        IReadOnlyList<TagSample> samples = Array.Empty<TagSample>();
        for (var tick = 0; tick < 20; tick++)
        {
            samples = model.Step(1.0);
        }

        Assert.Equal(20, step.Sequence);
        Assert.Equal(TimeSpan.FromSeconds(20), step.SimulatedAt);
        Assert.Equal(
            samples.Select(sample => sample.TagId),
            step.Samples.Select(sample => sample.TagId));
        Assert.Equal(Level(samples), Level(step.Samples), precision: 6);
        Assert.Equal(PumpEnabled(samples), PumpEnabled(step.Samples));
    }

    private static SimulationStepOutput ReadExample()
    {
        using var example = ReadJson(Path.Combine(TelemetryDirectory, "examples"), "simulation-step.valid.json");
        var root = example.RootElement;

        Assert.Equal("1.0", root.GetProperty("schemaVersion").GetString());

        var samples = root.GetProperty("samples").EnumerateArray()
            .Select(sample => new TagSample(sample.GetProperty("tagId").GetString()!, ToValue(sample.GetProperty("value"))))
            .ToArray();

        return new SimulationStepOutput(
            root.GetProperty("projectId").GetGuid(),
            root.GetProperty("instanceId").GetGuid(),
            root.GetProperty("sequence").GetInt64(),
            TimeSpan.FromSeconds(root.GetProperty("simulatedAtSeconds").GetDouble()),
            samples);
    }

    private static SimulatorValue ToValue(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.True or JsonValueKind.False => SimulatorValue.Boolean(value.GetBoolean()),
        JsonValueKind.Number => SimulatorValue.Float(value.GetDouble()),
        _ => throw new InvalidOperationException($"Unsupported sample value: {value.ValueKind}.")
    };

    private static double Level(IEnumerable<TagSample> samples) =>
        samples.Single(sample => sample.TagId == TankModelFactory.LevelTag).Value.AsFloat();

    private static bool PumpEnabled(IEnumerable<TagSample> samples) =>
        samples.Single(sample => sample.TagId == TankModelFactory.PumpEnabledTag).Value.AsBoolean();

    private static IEnumerable<string> PropertyNames<T>() =>
        typeof(T).GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(property => property.Name != "EqualityContract")
            .Select(property => property.Name)
            .Order();

    private static string KeyPattern(JsonDocument schema) =>
        schema.RootElement.GetProperty("$defs").GetProperty("key").GetProperty("pattern").GetString()!;

    private static IEnumerable<string?> Strings(JsonElement array) => array.EnumerateArray().Select(item => item.GetString());

    private static JsonDocument ReadJson(string directory, string fileName) =>
        JsonDocument.Parse(File.ReadAllBytes(Path.Combine(directory, fileName)));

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

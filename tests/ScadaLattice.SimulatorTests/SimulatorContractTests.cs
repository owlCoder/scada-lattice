using System.Text.Json;
using System.Text.RegularExpressions;
using ScadaLattice.Application.Tags;
using ScadaLattice.Simulators.Conveyor;
using ScadaLattice.Simulators.Sdk;
using ScadaLattice.Simulators.Tank;

namespace ScadaLattice.SimulatorTests;

/// <summary>
/// The checks every simulator must pass, whatever it simulates (NF-SC-06). A new simulator is added to
/// <see cref="Simulators"/> and to the <c>[InlineData]</c> lines, and then has to pass all of them unchanged.
/// </summary>
public class SimulatorContractTests
{
    private const string Tank = "tank-model";
    private const string Conveyor = "conveyor-model";

    /// <summary>Every simulator of the platform, with the folder that holds its manifest.json.</summary>
    private static readonly Dictionary<string, (ISimulatorModelFactory Factory, string Folder)> Simulators = new()
    {
        [Tank] = (new TankModelFactory(), "tank_example"),
        [Conveyor] = (new ConveyorModelFactory(), "conveyor_example")
    };

    private static readonly Regex Key = new("^[A-Za-z][A-Za-z0-9._-]{0,63}$");

    [Theory]
    [InlineData(Tank)]
    [InlineData(Conveyor)]
    public void Manifest_IsComplete_AndItsIdsAreUnique(string definitionId)
    {
        var manifest = Simulators[definitionId].Factory.Manifest;

        Assert.Equal("1.0", manifest.SchemaVersion);
        Assert.Equal(definitionId, manifest.DefinitionId);
        Assert.Matches(Key, manifest.DefinitionId);
        Assert.False(string.IsNullOrWhiteSpace(manifest.Name));
        Assert.NotEmpty(manifest.Tags);
        Assert.All(manifest.Parameters.Keys, name => Assert.Matches(Key, name));
        Assert.All(manifest.Parameters.Values, value => Assert.True(double.IsFinite(value)));
        Assert.All(manifest.Tags, tag => Assert.Matches(Key, tag.Id));
        Assert.All(manifest.Commands, command => Assert.Matches(Key, command.Id));
        Assert.Equal(manifest.Tags.Count, manifest.Tags.Select(tag => tag.Id).Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(manifest.Commands.Count, manifest.Commands.Select(command => command.Id).Distinct(StringComparer.Ordinal).Count());
    }

    [Theory]
    [InlineData(Tank)]
    [InlineData(Conveyor)]
    public void Manifest_TagsFitTheTagModelOfThePlatform(string definitionId)
    {
        var manifest = Simulators[definitionId].Factory.Manifest;

        // The same check the platform runs before it registers an instance (SC-04).
        SimulatorTagRegistrar.Validate(manifest.Tags);
    }

    [Theory]
    [InlineData(Tank)]
    [InlineData(Conveyor)]
    public void ManifestFile_SaysTheSameAsTheManifestInCode(string definitionId)
    {
        var (factory, folder) = Simulators[definitionId];
        var manifest = factory.Manifest;
        using var document = JsonDocument.Parse(File.ReadAllBytes(
            Path.Combine(FindRepositoryRoot(), "simulators", folder, "manifest.json")));
        var file = document.RootElement;

        Assert.Equal(manifest.SchemaVersion, file.GetProperty("schemaVersion").GetString());
        Assert.Equal(manifest.DefinitionId, file.GetProperty("definitionId").GetString());
        Assert.Equal(manifest.Name, file.GetProperty("name").GetString());
        Assert.Equal(
            manifest.Parameters.OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => (pair.Key, pair.Value)),
            file.GetProperty("parameters").EnumerateObject()
                .OrderBy(property => property.Name, StringComparer.Ordinal)
                .Select(property => (property.Name, property.Value.GetDouble())));
        Assert.Equal(
            manifest.Tags.Select(tag => (tag.Id, Token(tag.Type), Token(tag.Access), tag.Unit, tag.Min, tag.Max)),
            file.GetProperty("tags").EnumerateArray().Select(tag => (
                tag.GetProperty("id").GetString()!,
                tag.GetProperty("type").GetString()!,
                tag.GetProperty("access").GetString()!,
                tag.TryGetProperty("unit", out var unit) ? unit.GetString() : null,
                tag.TryGetProperty("min", out var min) ? min.GetDouble() : (double?)null,
                tag.TryGetProperty("max", out var max) ? max.GetDouble() : (double?)null)));
        Assert.Equal(
            manifest.Commands.Select(command => (command.Id, Arguments: string.Join(",", command.Args
                .OrderBy(pair => pair.Key, StringComparer.Ordinal)
                .Select(pair => pair.Key + ":" + Token(pair.Value))))),
            file.GetProperty("commands").EnumerateArray().Select(command => (
                command.GetProperty("id").GetString()!,
                string.Join(",", command.GetProperty("args").EnumerateObject()
                    .OrderBy(property => property.Name, StringComparer.Ordinal)
                    .Select(property => property.Name + ":" + property.Value.GetString())))));
    }

    [Theory]
    [InlineData(Tank)]
    [InlineData(Conveyor)]
    public void Step_ReturnsOneSampleOfTheDeclaredTypeForEveryTag(string definitionId)
    {
        var factory = Simulators[definitionId].Factory;
        var model = factory.Create(factory.Manifest.Parameters);

        for (var step = 0; step < 50; step++)
        {
            var samples = model.Step(1);

            Assert.Equal(factory.Manifest.Tags.Select(tag => tag.Id), samples.Select(sample => sample.TagId));
            foreach (var tag in factory.Manifest.Tags)
            {
                var value = samples.Single(sample => sample.TagId == tag.Id).Value;
                Assert.Equal(tag.Type, value.Type);
                if (Number(value) is { } number)
                {
                    Assert.True(tag.Min is null || number >= tag.Min, $"{tag.Id} is below its minimum.");
                    Assert.True(tag.Max is null || number <= tag.Max, $"{tag.Id} is above its maximum.");
                }
            }
        }
    }

    [Theory]
    [InlineData(Tank)]
    [InlineData(Conveyor)]
    public void Step_WithoutPositiveTime_IsRejected(string definitionId)
    {
        var factory = Simulators[definitionId].Factory;
        var model = factory.Create(factory.Manifest.Parameters);

        Assert.Throws<ArgumentOutOfRangeException>(() => model.Step(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => model.Step(-1));
    }

    [Theory]
    [InlineData(Tank)]
    [InlineData(Conveyor)]
    public void SameStartAndSameSteps_GiveTheSameValues(string definitionId)
    {
        var factory = Simulators[definitionId].Factory;
        var first = factory.Create(factory.Manifest.Parameters);
        var second = factory.Create(factory.Manifest.Parameters);

        for (var step = 0; step < 50; step++)
        {
            Assert.Equal(first.Step(0.5), second.Step(0.5));
        }
    }

    [Theory]
    [InlineData(Tank)]
    [InlineData(Conveyor)]
    public void TwoInstances_DoNotShareState(string definitionId)
    {
        var factory = Simulators[definitionId].Factory;
        var busy = factory.Create(factory.Manifest.Parameters);
        var fresh = factory.Create(factory.Manifest.Parameters);
        var reference = factory.Create(factory.Manifest.Parameters);

        for (var step = 0; step < 100; step++)
        {
            busy.Step(1);
        }

        // Whatever happened to the busy instance, a fresh one behaves like any other fresh one.
        Assert.Equal(reference.Step(1), fresh.Step(1));
    }

    [Theory]
    [InlineData(Tank)]
    [InlineData(Conveyor)]
    public void UnknownCommand_IsRejectedWithAReason_AndChangesNothing(string definitionId)
    {
        var factory = Simulators[definitionId].Factory;
        var model = factory.Create(factory.Manifest.Parameters);
        var reference = factory.Create(factory.Manifest.Parameters);

        var result = model.HandleCommand("no_such_command", new Dictionary<string, SimulatorValue>());

        Assert.False(result.Accepted);
        Assert.False(string.IsNullOrWhiteSpace(result.Reason));
        Assert.Equal(reference.Step(1), model.Step(1));
    }

    [Theory]
    [InlineData(Tank)]
    [InlineData(Conveyor)]
    public void DeclaredCommand_WithoutItsArguments_IsRejected_AndChangesNothing(string definitionId)
    {
        var factory = Simulators[definitionId].Factory;

        foreach (var command in factory.Manifest.Commands.Where(command => command.Args.Count > 0))
        {
            var model = factory.Create(factory.Manifest.Parameters);
            var reference = factory.Create(factory.Manifest.Parameters);

            var result = model.HandleCommand(command.Id, new Dictionary<string, SimulatorValue>());

            Assert.False(result.Accepted, $"{command.Id} was accepted without arguments.");
            Assert.Equal(reference.Step(1), model.Step(1));
        }
    }

    private static double? Number(SimulatorValue value) => value.Type switch
    {
        SimulatorValueType.Float => value.AsFloat(),
        SimulatorValueType.Integer => value.AsInteger(),
        _ => null
    };

    private static string Token(SimulatorValueType type) => type switch
    {
        SimulatorValueType.Float => "float",
        SimulatorValueType.Integer => "integer",
        SimulatorValueType.Boolean => "boolean",
        _ => throw new ArgumentOutOfRangeException(nameof(type))
    };

    private static string Token(SimulatorTagAccess access) => access switch
    {
        SimulatorTagAccess.Read => "read",
        SimulatorTagAccess.ReadWrite => "readwrite",
        _ => throw new ArgumentOutOfRangeException(nameof(access))
    };

    private static string FindRepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (Directory.Exists(Path.Combine(directory.FullName, "simulators"))
                && Directory.Exists(Path.Combine(directory.FullName, "backend")))
            {
                return directory.FullName;
            }
        }

        throw new DirectoryNotFoundException("Repository root with the simulators directory was not found.");
    }
}

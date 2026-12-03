using ScadaLattice.Application.Tags;
using ScadaLattice.Domain.Tags;
using ScadaLattice.Infrastructure.TagRegistry.InMemory;
using ScadaLattice.Simulators.Sdk;
using ScadaLattice.Simulators.Tank;
using ScadaLattice.TagTests.Support;

namespace ScadaLattice.TagTests.Simulators;

public class SimulatorTagRegistrarTests
{
    private static readonly Guid InstanceId = TagExamples.InstanceA;

    private static readonly TagDescriptor Level =
        new("level", SimulatorValueType.Float, SimulatorTagAccess.Read, "%", 0, 100);

    [Fact]
    public void The_tank_manifest_becomes_simulator_tags_of_the_instance()
    {
        var tags = SimulatorTagRegistrar.ToDefinitions(TagExamples.ProjectId, InstanceId, new TankModelFactory().Manifest.Tags);

        Assert.Equal(new[] { TagExamples.LevelKey, TagExamples.PumpEnabledManifestKey }, tags.Select(tag => tag.Key));
        Assert.All(tags, tag =>
        {
            Assert.Equal(TagExamples.ProjectId, tag.ProjectId);
            Assert.Equal(TagSourceKind.Simulator, tag.SourceKind);
            Assert.Equal(InstanceId, tag.SourceId);
            Assert.NotEqual(Guid.Empty, tag.Id);
        });
        Assert.NotEqual(tags[0].Id, tags[1].Id);

        var level = tags[0];
        Assert.Equal(TagDataType.Float, level.DataType);
        Assert.Equal(TagAccess.Read, level.Access);
        Assert.Equal("%", level.Unit);
        Assert.Equal(TagValue.Float(0), level.Range!.Min);
        Assert.Equal(TagValue.Float(100), level.Range.Max);

        Assert.Equal(TagExamples.ManifestPumpEnabled(sourceId: InstanceId, id: tags[1].Id), tags[1]);
    }

    [Fact]
    public void The_tank_manifest_passes_validation()
    {
        Assert.Null(Record.Exception(() => SimulatorTagRegistrar.Validate(new TankModelFactory().Manifest.Tags)));
    }

    [Fact]
    public void Integer_bounds_become_exact_whole_numbers_across_the_whole_range()
    {
        var tags = SimulatorTagRegistrar.ToDefinitions(TagExamples.ProjectId, InstanceId, new[]
        {
            new TagDescriptor("pump.starts", SimulatorValueType.Integer, SimulatorTagAccess.Read, Min: 0, Max: 9_007_199_254_740_992),
            new TagDescriptor("counter", SimulatorValueType.Integer, SimulatorTagAccess.Read,
                Min: -9_223_372_036_854_775_808.0, Max: 9_223_372_036_854_774_784.0)
        });

        Assert.Equal(TagValue.Integer(0), tags[0].Range!.Min);
        Assert.Equal(TagValue.Integer(9_007_199_254_740_992), tags[0].Range!.Max);
        Assert.Equal(TagValue.Integer(long.MinValue), tags[1].Range!.Min);
        Assert.Equal(TagValue.Integer(9_223_372_036_854_774_784), tags[1].Range!.Max);
    }

    [Theory]
    [InlineData("unit-on-boolean", "tags[1].unit")]
    [InlineData("min-on-boolean", "tags[1].min")]
    [InlineData("max-on-boolean", "tags[1].max")]
    [InlineData("min-equal-to-max", "tags[1].max")]
    [InlineData("min-above-max", "tags[1].max")]
    [InlineData("integer-with-fraction", "tags[1].min")]
    [InlineData("integer-above-long", "tags[1].max")]
    [InlineData("integer-below-long", "tags[1].min")]
    [InlineData("integer-at-two-to-the-63", "tags[1].max")]
    [InlineData("bound-not-a-number", "tags[1].min")]
    [InlineData("bound-infinite", "tags[1].max")]
    [InlineData("invalid-id", "tags[1].id")]
    [InlineData("same-id-twice", "tags[1].id")]
    [InlineData("unit-too-long", "tags[1].unit")]
    [InlineData("control-character-in-unit", "tags[1].unit")]
    [InlineData("unknown-type", "tags[1].type")]
    [InlineData("unknown-access", "tags[1].access")]
    public void A_manifest_that_breaks_a_tag_rule_is_rejected_with_the_tag_and_field(string problem, string field)
    {
        var tags = new[] { Level, Broken(problem) };

        var mapped = Assert.Throws<InvalidTagDefinitionException>(() =>
            SimulatorTagRegistrar.ToDefinitions(TagExamples.ProjectId, InstanceId, tags));
        var validated = Assert.Throws<InvalidTagDefinitionException>(() => SimulatorTagRegistrar.Validate(tags));

        Assert.Equal(field, mapped.Field);
        Assert.Equal(field, validated.Field);
        Assert.Equal(InvalidTagDefinitionException.ErrorCode, mapped.Code);
    }

    [Fact]
    public void A_missing_tag_entry_is_reported_with_its_index()
    {
        var exception = Assert.Throws<InvalidTagDefinitionException>(() =>
            SimulatorTagRegistrar.Validate(new[] { Level, null! }));

        Assert.Equal("tags[1]", exception.Field);
    }

    [Fact]
    public async Task Register_stores_every_tag_with_one_registry_call()
    {
        var registry = new RecordingTagRegistry(new InMemoryTagRegistry(new InMemoryTagStore()));

        await new SimulatorTagRegistrar(registry).RegisterAsync(TagExamples.ProjectId, InstanceId, new TankModelFactory().Manifest.Tags);

        Assert.Equal(1, registry.AddCalls);
        Assert.Equal(2, (await registry.ListAsync(TagExamples.ProjectId, InstanceId)).Count);
    }

    [Fact]
    public async Task Register_checks_the_manifest_before_touching_the_registry()
    {
        var registrar = new SimulatorTagRegistrar(new ThrowingTagRegistry());

        var exception = await Record.ExceptionAsync(() =>
            registrar.RegisterAsync(TagExamples.ProjectId, InstanceId, new[] { Level, Broken("unit-on-boolean") }));

        Assert.Equal("tags[1].unit", Assert.IsType<InvalidTagDefinitionException>(exception).Field);
    }

    private static TagDescriptor Broken(string problem) => problem switch
    {
        "unit-on-boolean" => new("pump_enabled", SimulatorValueType.Boolean, SimulatorTagAccess.ReadWrite, Unit: "on"),
        "min-on-boolean" => new("pump_enabled", SimulatorValueType.Boolean, SimulatorTagAccess.ReadWrite, Min: 0),
        "max-on-boolean" => new("pump_enabled", SimulatorValueType.Boolean, SimulatorTagAccess.ReadWrite, Max: 1),
        "min-equal-to-max" => new("flow", SimulatorValueType.Float, SimulatorTagAccess.Read, Min: 5, Max: 5),
        "min-above-max" => new("flow", SimulatorValueType.Float, SimulatorTagAccess.Read, Min: 10, Max: 0),
        "integer-with-fraction" => new("pump.starts", SimulatorValueType.Integer, SimulatorTagAccess.Read, Min: 0.5),
        "integer-above-long" => new("pump.starts", SimulatorValueType.Integer, SimulatorTagAccess.Read, Max: 1e19),
        "integer-below-long" => new("pump.starts", SimulatorValueType.Integer, SimulatorTagAccess.Read, Min: -1e19),
        "integer-at-two-to-the-63" => new("pump.starts", SimulatorValueType.Integer, SimulatorTagAccess.Read, Max: 9_223_372_036_854_775_808.0),
        "bound-not-a-number" => new("flow", SimulatorValueType.Float, SimulatorTagAccess.Read, Min: double.NaN),
        "bound-infinite" => new("flow", SimulatorValueType.Float, SimulatorTagAccess.Read, Max: double.PositiveInfinity),
        "invalid-id" => new("tank level", SimulatorValueType.Float, SimulatorTagAccess.Read),
        "same-id-twice" => new("level", SimulatorValueType.Float, SimulatorTagAccess.Read),
        "unit-too-long" => new("flow", SimulatorValueType.Float, SimulatorTagAccess.Read, Unit: new string('u', TagDefinition.MaxUnitLength + 1)),
        "control-character-in-unit" => new("flow", SimulatorValueType.Float, SimulatorTagAccess.Read, Unit: "m\u0001"),
        "unknown-type" => new("flow", (SimulatorValueType)99, SimulatorTagAccess.Read),
        "unknown-access" => new("flow", SimulatorValueType.Float, (SimulatorTagAccess)99),
        _ => throw new ArgumentOutOfRangeException(nameof(problem), problem, "Unknown problem.")
    };
}

using Microsoft.Extensions.DependencyInjection;
using ScadaLattice.Application.Tags;
using ScadaLattice.Application.Tags.Telemetry;
using ScadaLattice.Domain.Tags;
using ScadaLattice.Infrastructure.TagRegistry;
using ScadaLattice.Infrastructure.Telemetry;
using ScadaLattice.Simulators.Sdk;
using ScadaLattice.Simulators.Tank;
using ScadaLattice.TagTests.Support;
using static ScadaLattice.TagTests.Telemetry.TelemetryIntakeFixture;

namespace ScadaLattice.TagTests.Telemetry;

public sealed class SimulatorStepIntakeTests
{
    private static readonly TimeSpan SimulatedAt = TimeSpan.FromSeconds(20);

    [Fact]
    public async Task The_output_of_the_real_tank_model_becomes_readings_of_its_manifest_tags()
    {
        var factory = new TankModelFactory();
        var tags = SimulatorTagRegistrar.ToDefinitions(TagExamples.ProjectId, TagExamples.InstanceA, factory.Manifest.Tags);
        var intake = await WithAsync(tags.ToArray());
        var model = factory.Create(factory.Manifest.Parameters);

        IReadOnlyList<TagSample> samples = Array.Empty<TagSample>();
        for (var step = 0; step < 20; step++)
        {
            samples = model.Step(1);
        }

        var results = await StepAsync(intake, samples.ToArray());

        // Specification 6.2: 4 m3 and 20 steps of 1 s give 5 m3, which is 50 %.
        Assert.Equal(tags.Select(tag => tag.Id), results.Select(result => result.Reading!.TagId));
        var level = results[0].Reading!;
        Assert.Equal(50, level.Value!.AsFloat(), 6);
        Assert.Equal(TagValue.Boolean(true), results[1].Reading!.Value);
        Assert.All(results, result =>
        {
            Assert.Equal(TagQuality.Good, result.Reading!.Quality);
            Assert.Equal(20, result.Reading.Sequence);
            Assert.Equal(SimulatedAt, result.Reading.SimulatedAt);
            Assert.Equal(Now, result.Reading.ReceivedAt);
        });
    }

    [Fact]
    public async Task Both_inputs_give_the_same_reading()
    {
        var intake = await WithAsync(TagExamples.Level());

        var message = await intake.SendAsync(Message());
        var step = await intake.Intake.AcceptStepAsync(
            TagExamples.ProjectId, TagExamples.InstanceA, 302, TimeSpan.FromSeconds(302), new[] { Level(52.5) });

        Assert.NotNull(message.Reading);
        Assert.Equal(message.Reading, Assert.Single(step).Reading);
    }

    [Fact]
    public async Task A_rejected_sample_does_not_affect_the_others()
    {
        var intake = await WithAsync(TagExamples.Level(), TagExamples.Flow());

        var results = await StepAsync(
            intake,
            new TagSample("pressure", SimulatorValue.Float(1)),
            Level(50),
            new TagSample("flow", SimulatorValue.Boolean(true)),
            new TagSample("not a key", SimulatorValue.Float(1)),
            null!,
            Level(150));

        Assert.Equal(
            new[] { "TAG_NOT_FOUND", null, "TAG_VALUE_TYPE_MISMATCH", "TAG_KEY_INVALID", "TAG_KEY_INVALID", null },
            results.Select(result => result.Rejection?.Code));
        Assert.Equal(TagQuality.Good, results[1].Reading!.Quality);
        Assert.Equal(TagQuality.Bad, results[5].Reading!.Quality);
        Assert.True(results[5].OutOfRange);
        Assert.Equal(
            (TagExamples.ProjectId, TagExamples.InstanceA, "flow", 20L, SimulatedAt, Now),
            (results[2].Rejection!.ProjectId, results[2].Rejection!.SourceId, results[2].Rejection!.TagKey,
                results[2].Rejection!.Sequence, results[2].Rejection!.SimulatedAt, results[2].Rejection!.ReceivedAt));
    }

    [Fact]
    public async Task An_integer_sample_is_not_converted_for_a_float_tag()
    {
        var intake = await WithAsync(TagExamples.Level());

        var result = Assert.Single(await StepAsync(intake, new TagSample("level", SimulatorValue.Integer(50))));

        Assert.Equal("TAG_VALUE_TYPE_MISMATCH", result.Rejection!.Code);
    }

    [Theory]
    [InlineData(-1, 1, "sequence")]
    [InlineData(1, -1, "simulatedAtSeconds")]
    public async Task A_step_with_an_invalid_order_or_time_is_rejected(long sequence, int seconds, string field)
    {
        var intake = await WithAsync(TagExamples.Level());

        var results = await intake.Intake.AcceptStepAsync(
            TagExamples.ProjectId, TagExamples.InstanceA, sequence, TimeSpan.FromSeconds(seconds), new[] { Level(50) });

        Assert.Equal(field, Assert.Single(results).Rejection!.Field);
    }

    [Fact]
    public async Task A_step_without_samples_gives_no_results()
    {
        Assert.Empty(await StepAsync(await WithAsync()));
    }

    [Fact]
    public void Every_simulator_type_translates_without_loss()
    {
        Assert.Equal(TagValue.Float(0.1), SimulatorValueMapper.ToTagValue(SimulatorValue.Float(0.1)));
        Assert.Equal(TagValue.Integer(long.MaxValue), SimulatorValueMapper.ToTagValue(SimulatorValue.Integer(long.MaxValue)));
        Assert.Equal(TagValue.Integer(long.MinValue), SimulatorValueMapper.ToTagValue(SimulatorValue.Integer(long.MinValue)));
        Assert.Equal(TagValue.Boolean(false), SimulatorValueMapper.ToTagValue(SimulatorValue.Boolean(false)));
    }

    [Fact]
    public async Task The_registration_provides_intake_over_the_registered_tags()
    {
        await using var provider = new ServiceCollection()
            .AddInMemoryTagRegistry()
            .AddTelemetryIntake()
            .BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
        await provider.GetRequiredService<ITagRegistry>().AddAsync(new[] { TagExamples.Level() });
        using var scope = provider.CreateScope();

        var results = await scope.ServiceProvider.GetRequiredService<TelemetryIntake>().AcceptStepAsync(
            TagExamples.ProjectId, TagExamples.InstanceA, 1, SimulatedAt, new[] { Level(50) });

        Assert.Equal(TimeSpan.Zero, Assert.Single(results).Reading!.ReceivedAt.Offset);
    }

    private static TagSample Level(double value) => new("level", SimulatorValue.Float(value));

    private static Task<IReadOnlyList<TelemetryIntakeResult>> StepAsync(
        TelemetryIntakeFixture intake, params TagSample[] samples) =>
        intake.Intake.AcceptStepAsync(TagExamples.ProjectId, TagExamples.InstanceA, 20, SimulatedAt, samples);
}

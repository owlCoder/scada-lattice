using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using ScadaLattice.Application.Tags;
using ScadaLattice.Application.Tags.Quality;
using ScadaLattice.Application.Tags.Storage;
using ScadaLattice.Application.Tags.Telemetry;
using ScadaLattice.Domain.Audit;
using ScadaLattice.Domain.Tags;
using ScadaLattice.Domain.Tags.Quality;
using ScadaLattice.Infrastructure.AuditRepository;
using ScadaLattice.Infrastructure.CurrentTagValues;
using ScadaLattice.Infrastructure.TagRegistry;
using ScadaLattice.Infrastructure.Telemetry;
using ScadaLattice.Simulators.Sdk;
using ScadaLattice.Simulators.Tank;
using ScadaLattice.TagTests.Support;

namespace ScadaLattice.TagTests.Storage;

/// <summary>
/// The whole path of SC-04 with the real tank model and the services of the application:
/// manifest, telemetry intake, history, current value, stale check and audit.
/// </summary>
public sealed class TankScenarioTests : IAsyncDisposable
{
    private static readonly TankModelFactory Factory = new();

    private readonly FakeTimeProvider _time = new(TagExamples.ReceivedAt);
    private readonly ServiceProvider _services;

    public TankScenarioTests()
    {
        _services = new ServiceCollection()
            .AddOptions()
            .AddSingleton(typeof(ILogger<>), typeof(NullLogger<>))
            .AddSingleton<TimeProvider>(_time)
            .AddInMemoryAuditRepository()
            .AddInMemoryTagRegistry()
            .AddTelemetryIntake()
            .AddInMemoryCurrentTagValues()
            .BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
    }

    public ValueTask DisposeAsync() => _services.DisposeAsync();

    /// <summary>AT-SC-01 and AT-SC-03: the reference tank reaches 50 % after 20 steps, next to a tank without inflow.</summary>
    [Fact]
    public async Task Two_tanks_with_the_same_tags_do_not_mix()
    {
        var first = await StartTankAsync(TagExamples.InstanceA);
        var second = await StartTankAsync(TagExamples.InstanceB);
        second.HandleCommand(
            TankModelFactory.SetPumpCommand,
            new Dictionary<string, SimulatorValue> { [TankModelFactory.EnabledArg] = SimulatorValue.Boolean(false) });

        for (var step = 1; step <= 20; step++)
        {
            await SendAsync(TagExamples.InstanceA, step, step, first.Step(1));
            await SendAsync(TagExamples.InstanceB, step, step, second.Step(1));
        }

        Assert.Equal(50, (await LevelAsync(TagExamples.InstanceA)).Reading.Value!.AsFloat(), precision: 6);
        Assert.Equal(30, (await LevelAsync(TagExamples.InstanceB)).Reading.Value!.AsFloat(), precision: 6);
    }

    /// <summary>AT-SC-07 and step 06 of the final scenario.</summary>
    [Fact]
    public async Task A_disconnected_simulator_becomes_stale_is_recorded_and_recovers()
    {
        var tank = await StartTankAsync(TagExamples.InstanceA);
        await SendAsync(TagExamples.InstanceA, 1, 1, tank.Step(1));
        var last = await LevelAsync(TagExamples.InstanceA);

        await PassAsync(seconds: 31);
        var stale = await LevelAsync(TagExamples.InstanceA);
        Assert.Equal(TagQuality.Stale, stale.Quality);
        Assert.Equal(last.Reading, stale.Reading);
        Assert.Equal(last.LastReliable, stale.LastReliable);

        await SendAsync(TagExamples.InstanceA, 2, 2, tank.Step(1));
        Assert.Equal(TagQuality.Good, (await LevelAsync(TagExamples.InstanceA)).Quality);

        var events = await _services.GetRequiredService<IAuditEventRepository>()
            .QueryAsync(new AuditEventQuery(ProjectId: TagExamples.ProjectId));
        Assert.Equal(2, events.Items.Count);
        Assert.All(events.Items, item => Assert.Equal(AuditedCurrentTagValueStore.QualityChangeAction, item.Action));
    }

    /// <summary>
    /// Section 6.3, step 02: the simulator works, but the level sensor repeats its last value. The frozen sample
    /// carries the simulation time of its last real measurement, so it goes stale and the pump does not.
    /// </summary>
    [Fact]
    public async Task A_frozen_sensor_becomes_stale_while_the_rest_of_the_tank_stays_good()
    {
        var tank = await StartTankAsync(TagExamples.InstanceA);
        var frozen = tank.Step(1).Where(IsLevel).ToList();
        await SendAsync(TagExamples.InstanceA, 1, 1, frozen);

        for (var step = 2; step <= 40; step++)
        {
            await PassAsync(seconds: 1);
            await SendAsync(TagExamples.InstanceA, step, step, tank.Step(1).Where(sample => !IsLevel(sample)).ToList());
            await SendAsync(TagExamples.InstanceA, step, 1, frozen);
        }

        Assert.Equal(TagQuality.Stale, (await LevelAsync(TagExamples.InstanceA)).Quality);
        Assert.Equal(
            TagQuality.Good, (await CurrentAsync(TagExamples.InstanceA, TankModelFactory.PumpEnabledTag)).Quality);

        static bool IsLevel(TagSample sample) => sample.TagId == TankModelFactory.LevelTag;
    }

    /// <summary>A removed simulator leaves neither values nor audit events, and the other one is not affected.</summary>
    [Fact]
    public async Task A_removed_simulator_leaves_no_values_and_no_events()
    {
        var removed = await StartTankAsync(TagExamples.InstanceA);
        var kept = await StartTankAsync(TagExamples.InstanceB);
        await SendAsync(TagExamples.InstanceA, 1, 1, removed.Step(1));
        await SendAsync(TagExamples.InstanceB, 1, 1, kept.Step(1));
        var value = await LevelAsync(TagExamples.InstanceA);

        await _services.GetRequiredService<ITagRegistry>().RemoveSourceAsync(TagExamples.ProjectId, TagExamples.InstanceA);
        await PassAsync(seconds: 31);

        var store = _services.GetRequiredService<ICurrentTagValueStore>();
        Assert.Null(await store.GetAsync(TagExamples.ProjectId, value.Reading.TagId));
        Assert.All(await store.ListAsync(), left => Assert.Equal(TagExamples.InstanceB, left.Reading.SourceId));
        await Assert.ThrowsAsync<TagNotFoundException>(() => store.ApplyAsync(value.Reading));

        var events = await _services.GetRequiredService<IAuditEventRepository>()
            .QueryAsync(new AuditEventQuery(ProjectId: TagExamples.ProjectId));
        Assert.Equal(2, events.Items.Count);
        Assert.All(events.Items, item => Assert.Equal(TagExamples.InstanceB, item.InstanceId));
    }

    private async Task<ISimulatorModel> StartTankAsync(Guid instanceId)
    {
        await using var scope = _services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<SimulatorTagRegistrar>()
            .RegisterAsync(TagExamples.ProjectId, instanceId, Factory.Manifest.Tags);
        return Factory.Create(Factory.Manifest.Parameters);
    }

    /// <summary>What the SC-03 adapter does with one step.</summary>
    private async Task SendAsync(
        Guid instanceId, long sequence, double simulatedAtSeconds, IReadOnlyList<TagSample> samples)
    {
        await using var scope = _services.CreateAsyncScope();
        var results = await scope.ServiceProvider.GetRequiredService<TelemetryIntake>().AcceptStepAsync(
            TagExamples.ProjectId, instanceId, sequence, TimeSpan.FromSeconds(simulatedAtSeconds), samples);
        await scope.ServiceProvider.GetRequiredService<TagReadingRecorder>().RecordStepAsync(results);
    }

    private async Task PassAsync(int seconds)
    {
        _time.Advance(TimeSpan.FromSeconds(seconds));
        await _services.GetServices<IHostedService>().OfType<StaleTagMonitor>().Single().CheckOnceAsync();
    }

    private Task<CurrentTagValue> LevelAsync(Guid instanceId) => CurrentAsync(instanceId, TankModelFactory.LevelTag);

    private async Task<CurrentTagValue> CurrentAsync(Guid instanceId, string key)
    {
        var tag = await _services.GetRequiredService<ITagLookup>().FindAsync(TagExamples.ProjectId, instanceId, key);
        var current = await _services.GetRequiredService<ICurrentTagValueStore>().GetAsync(TagExamples.ProjectId, tag!.Id);
        return current!;
    }
}

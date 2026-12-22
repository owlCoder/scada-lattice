using ScadaLattice.Application.Simulators.Lifecycle;
using ScadaLattice.Infrastructure.SimulationTelemetry;
using ScadaLattice.Simulators.Sdk;

namespace ScadaLattice.LifecycleTests.Telemetry;

/// <summary>
/// The in-memory telemetry publisher keeps the newest step of each instance, counts every accepted step and rejects a
/// step that breaks the simulation step contract.
/// </summary>
public sealed class InMemoryTelemetryPublisherTests
{
    private static readonly Guid ProjectA = Guid.Parse("a0000000-0000-0000-0000-000000000001");
    private static readonly Guid ProjectB = Guid.Parse("b0000000-0000-0000-0000-000000000002");

    private readonly InMemoryTelemetryPublisher _publisher = new();

    [Fact]
    public async Task Publish_SeveralSteps_KeepsTheNewestAndCountsEach()
    {
        var instanceId = Guid.NewGuid();

        await _publisher.PublishAsync(Step(ProjectA, instanceId, sequence: 1, seconds: 1, level: 40.5));
        await _publisher.PublishAsync(Step(ProjectA, instanceId, sequence: 2, seconds: 2, level: 41));

        var latest = _publisher.GetLatest(ProjectA, instanceId);
        Assert.NotNull(latest);
        Assert.Equal(2, latest.Sequence);
        Assert.Equal(TimeSpan.FromSeconds(2), latest.SimulatedAt);
        Assert.Equal(41, latest.Samples[0].Value.AsFloat());
        Assert.Equal(2, _publisher.PublishedCount);
    }

    [Fact]
    public async Task Publish_OlderStepAfterNewer_KeepsTheNewer()
    {
        var instanceId = Guid.NewGuid();

        await _publisher.PublishAsync(Step(ProjectA, instanceId, sequence: 5, seconds: 5, level: 42));
        await _publisher.PublishAsync(Step(ProjectA, instanceId, sequence: 3, seconds: 3, level: 41));

        Assert.Equal(5, _publisher.GetLatest(ProjectA, instanceId)!.Sequence);
        Assert.Equal(2, _publisher.PublishedCount);
    }

    [Fact]
    public async Task Publish_TwoInstances_KeepsTheirStepsApart()
    {
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();

        await _publisher.PublishAsync(Step(ProjectA, first, sequence: 7, seconds: 7, level: 43.5));
        await _publisher.PublishAsync(Step(ProjectA, second, sequence: 1, seconds: 1, level: 40.5));

        Assert.Equal(7, _publisher.GetLatest(ProjectA, first)!.Sequence);
        Assert.Equal(1, _publisher.GetLatest(ProjectA, second)!.Sequence);
    }

    [Fact]
    public async Task Publish_SameInstanceIdInAnotherProject_IsKeptApart()
    {
        var instanceId = Guid.NewGuid();

        await _publisher.PublishAsync(Step(ProjectA, instanceId, sequence: 4, seconds: 4, level: 42));

        Assert.NotNull(_publisher.GetLatest(ProjectA, instanceId));
        Assert.Null(_publisher.GetLatest(ProjectB, instanceId));
    }

    [Fact]
    public void GetLatest_InstanceThatPublishedNothing_ReturnsNull()
    {
        Assert.Null(_publisher.GetLatest(ProjectA, Guid.NewGuid()));
        Assert.Equal(0, _publisher.PublishedCount);
    }

    [Fact]
    public async Task Publish_StepWithoutSamples_IsAccepted()
    {
        var instanceId = Guid.NewGuid();
        var step = new SimulationStepOutput(ProjectA, instanceId, 1, TimeSpan.FromSeconds(1), Array.Empty<TagSample>());

        await _publisher.PublishAsync(step);

        Assert.Empty(_publisher.GetLatest(ProjectA, instanceId)!.Samples);
    }

    public static TheoryData<SimulationStepOutput> InvalidSteps => new()
    {
        new SimulationStepOutput(Guid.Empty, Guid.NewGuid(), 1, TimeSpan.FromSeconds(1), Array.Empty<TagSample>()),
        new SimulationStepOutput(ProjectA, Guid.Empty, 1, TimeSpan.FromSeconds(1), Array.Empty<TagSample>()),
        new SimulationStepOutput(ProjectA, Guid.NewGuid(), 0, TimeSpan.FromSeconds(1), Array.Empty<TagSample>()),
        new SimulationStepOutput(ProjectA, Guid.NewGuid(), 1, TimeSpan.Zero, Array.Empty<TagSample>()),
        new SimulationStepOutput(ProjectA, Guid.NewGuid(), 1, TimeSpan.FromSeconds(1), null!)
    };

    [Theory]
    [MemberData(nameof(InvalidSteps))]
    public async Task Publish_StepThatBreaksTheContract_IsRejectedAndNotKept(SimulationStepOutput step)
    {
        await Assert.ThrowsAsync<ArgumentException>(() => _publisher.PublishAsync(step));

        Assert.Null(_publisher.GetLatest(step.ProjectId, step.InstanceId));
        Assert.Equal(0, _publisher.PublishedCount);
    }

    [Fact]
    public async Task Publish_NullStep_IsRejected()
    {
        await Assert.ThrowsAsync<ArgumentNullException>(() => _publisher.PublishAsync(null!));
    }

    [Fact]
    public async Task Publish_CancelledRequest_ThrowsAndKeepsNothing()
    {
        var instanceId = Guid.NewGuid();
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => _publisher.PublishAsync(Step(ProjectA, instanceId, 1, 1, 40.5), cancelled.Token));

        Assert.Null(_publisher.GetLatest(ProjectA, instanceId));
        Assert.Equal(0, _publisher.PublishedCount);
    }

    [Fact]
    public async Task Publish_ManyInstancesInParallel_CountsEveryStep()
    {
        var instances = Enumerable.Range(0, 64).Select(_ => Guid.NewGuid()).ToArray();

        await Task.WhenAll(instances.Select(instanceId =>
            Task.Run(() => _publisher.PublishAsync(Step(ProjectA, instanceId, 1, 1, 40.5)))));

        Assert.Equal(instances.Length, _publisher.PublishedCount);
        Assert.All(instances, instanceId => Assert.NotNull(_publisher.GetLatest(ProjectA, instanceId)));
    }

    private static SimulationStepOutput Step(Guid projectId, Guid instanceId, long sequence, double seconds, double level) =>
        new(
            projectId,
            instanceId,
            sequence,
            TimeSpan.FromSeconds(seconds),
            new[]
            {
                new TagSample("level", SimulatorValue.Float(level)),
                new TagSample("pump_enabled", SimulatorValue.Boolean(true))
            });
}

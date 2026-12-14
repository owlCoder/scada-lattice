using ScadaLattice.Application.Simulators.Lifecycle;
using ScadaLattice.Domain.Simulators;
using ScadaLattice.Infrastructure.SimulationRuntime;
using ScadaLattice.Simulators.Sdk;

namespace ScadaLattice.LifecycleTests.Runtime;

public sealed class SimulationWorkerTests
{
    [Fact]
    public async Task Worker_AdvancesActiveInstanceAndStopsCleanly()
    {
        var projectId = Guid.NewGuid();
        var instanceId = Guid.NewGuid();
        var factory = new CountingModelFactory("tank-model");
        var runtime = new SimulationRuntime([factory]);

        var running = SimulatorInstance.CreateReady(
            instanceId, projectId, "tank-model", "tank-worker", new Dictionary<string, double>()).Start(1);

        await runtime.ApplyAsync(running, LifecycleOperation.Start);

        var worker = new SimulationWorker(
            runtime,
            dtSeconds: 1.0,
            tickInterval: TimeSpan.FromMilliseconds(15));

        await worker.StartAsync();

        var deadline = DateTime.UtcNow.AddMilliseconds(500);
        while (factory.TotalSteps < 1 && DateTime.UtcNow < deadline)
        {
            await Task.Delay(10);
        }

        await worker.StopAsync();

        var stepsAfterStop = factory.TotalSteps;
        Assert.True(stepsAfterStop >= 1);

        await Task.Delay(50);
        Assert.Equal(stepsAfterStop, factory.TotalSteps);
    }

    [Fact]
    public async Task Worker_DoesNotStopWhenHttpRequestTokenIsCancelled()
    {
        var projectId = Guid.NewGuid();
        var instanceId = Guid.NewGuid();
        var factory = new CountingModelFactory("tank-model");
        var runtime = new SimulationRuntime([factory]);

        using var httpRequestCts = new CancellationTokenSource();

        var running = SimulatorInstance.CreateReady(
            instanceId, projectId, "tank-model", "tank-http", new Dictionary<string, double>()).Start(1);

        await runtime.ApplyAsync(running, LifecycleOperation.Start, httpRequestCts.Token);

        await httpRequestCts.CancelAsync();

        Assert.True(await runtime.ExecuteTickAsync(projectId, instanceId, dtSeconds: 1.0));
        Assert.Equal(1, factory.TotalSteps);
    }

    private sealed class CountingModelFactory : ISimulatorModelFactory
    {
        private readonly CountingModel _model = new();

        public CountingModelFactory(string definitionId)
        {
            Manifest = new SimulatorManifest(
                SchemaVersion: "1.0",
                DefinitionId: definitionId,
                Name: definitionId,
                Parameters: new Dictionary<string, double>(),
                Tags: Array.Empty<TagDescriptor>(),
                Commands: Array.Empty<CommandDescriptor>());
        }

        public SimulatorManifest Manifest { get; }
        public int TotalSteps => _model.Steps;

        public ISimulatorModel Create(IReadOnlyDictionary<string, double> parameters) => _model;
    }

    private sealed class CountingModel : ISimulatorModel
    {
        public int Steps { get; private set; }

        public IReadOnlyList<TagSample> Step(double dtSeconds)
        {
            Steps++;
            return Array.Empty<TagSample>();
        }

        public CommandResult HandleCommand(string commandId, IReadOnlyDictionary<string, SimulatorValue> args)
            => throw new NotSupportedException("Commands are not tested in this worker test model.");
    }
}

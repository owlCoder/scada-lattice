using ScadaLattice.Application.Simulators.Lifecycle;
using ScadaLattice.Domain.Simulators;
using ScadaLattice.Infrastructure.SimulationRuntime;
using ScadaLattice.Simulators.Sdk;

namespace ScadaLattice.LifecycleTests.Runtime;

public sealed class LifecycleConcurrencyTests
{
    [Fact]
    public async Task RunExclusiveAsync_SerializesWorkOnSameInstanceWithoutOverlap()
    {
        var projectId = Guid.NewGuid();
        var instanceId = Guid.NewGuid();
        var runtime = new SimulationRuntime([]);

        var activeOperations = 0;
        var maxConcurrentOperations = 0;
        var gateObj = new object();

        Task<int> RunOp(int id) => runtime.RunExclusiveAsync(projectId, instanceId, async _ =>
        {
            lock (gateObj)
            {
                activeOperations++;
                if (activeOperations > maxConcurrentOperations)
                    maxConcurrentOperations = activeOperations;
            }

            try
            {
                await Task.Delay(20);
                return id;
            }
            finally
            {
                lock (gateObj)
                {
                    activeOperations--;
                }
            }
        });

        var results = await Task.WhenAll(RunOp(1), RunOp(2), RunOp(3));

        Assert.Equal(3, results.Length);
        Assert.Equal(1, maxConcurrentOperations);
    }

    [Fact]
    public async Task PauseDuringTick_CompletesCurrentStepAndDoesNotDeadlock()
    {
        var projectId = Guid.NewGuid();
        var instanceId = Guid.NewGuid();
        var factory = new BlockingStepModelFactory("blocking-model");
        var runtime = new SimulationRuntime([factory]);

        var running = SimulatorInstance.CreateReady(
            instanceId, projectId, "blocking-model", "tank-sync", new Dictionary<string, double>()).Start(1);

        await runtime.ApplyAsync(running, LifecycleOperation.Start);

        var tickTask = Task.Run(() => runtime.ExecuteTickAsync(projectId, instanceId, dtSeconds: 1.0));
        await factory.LatestModel!.StepEntered.WaitAsync(TimeSpan.FromSeconds(2));

        var pauseTask = Task.Run(async () =>
        {
            var paused = running.Pause(2);
            await runtime.ApplyAsync(paused, LifecycleOperation.Pause);
            return true;
        });

        await Task.Delay(25);
        Assert.False(pauseTask.IsCompleted);

        factory.LatestModel.ReleaseStep.Release();

        var completed = await Task.WhenAll(tickTask, pauseTask).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(completed[0]);
        Assert.True(completed[1]);

        Assert.False(await runtime.ExecuteTickAsync(projectId, instanceId, dtSeconds: 1.0));
    }

    private sealed class BlockingStepModelFactory : ISimulatorModelFactory
    {
        public BlockingStepModelFactory(string definitionId)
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
        public BlockingStepModel? LatestModel { get; private set; }

        public ISimulatorModel Create(IReadOnlyDictionary<string, double> parameters)
        {
            LatestModel = new BlockingStepModel();
            return LatestModel;
        }
    }

    private sealed class BlockingStepModel : ISimulatorModel, IDisposable
    {
        public SemaphoreSlim StepEntered { get; } = new(0, 1);
        public SemaphoreSlim ReleaseStep { get; } = new(0, 1);

        public IReadOnlyList<TagSample> Step(double dtSeconds)
        {
            StepEntered.Release();
            if (!ReleaseStep.Wait(TimeSpan.FromSeconds(5)))
                throw new TimeoutException("Timed out waiting to release step.");

            return Array.Empty<TagSample>();
        }

        public CommandResult HandleCommand(string commandId, IReadOnlyDictionary<string, SimulatorValue> args)
            => throw new NotSupportedException("Commands are not tested in this concurrency test model.");

        public void Dispose()
        {
            StepEntered.Dispose();
            ReleaseStep.Dispose();
        }
    }
}

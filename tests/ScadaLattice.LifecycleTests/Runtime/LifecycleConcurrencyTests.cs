
using ScadaLattice.Application.Simulators.Lifecycle;
using ScadaLattice.Domain.Simulators;
using ScadaLattice.Infrastructure.SimulationRuntime;
using ScadaLattice.LifecycleTests.Application;
using ScadaLattice.Simulators.Sdk;
using System;
using System.Collections.Concurrent;
using Microsoft.Extensions.Logging.Abstractions;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace ScadaLattice.LifecycleTests.Runtime;

public sealed class LifecycleConcurrencyTests
{
    [Fact]
    public async Task RunExclusiveAsync_SerializesWorkOnSameInstanceWithoutOverlap()
    {
        var projectId = Guid.NewGuid();
        var instanceId = Guid.NewGuid();

        var store = new TestLifecycleInstanceStore();

        var runtime = new SimulationRuntime(
            Array.Empty<ISimulatorModelFactory>(),
            store,
            new AuditStub(),
            new FixedTimeProvider(),
            NullLogger<SimulationRuntime>.Instance);

        var activeOperations = 0;
        var maxConcurrentOperations = 0;
        var sync = new object();

        Task<int> RunOp(int id) =>
            runtime.RunExclusiveAsync(
                projectId,
                instanceId,
                async _ =>
                {
                    lock (sync)
                    {
                        activeOperations++;

                        maxConcurrentOperations = Math.Max(
                            maxConcurrentOperations,
                            activeOperations);
                    }

                    try
                    {
                        await Task.Delay(50);
                        return id;
                    }
                    finally
                    {
                        lock (sync)
                        {
                            activeOperations--;
                        }
                    }
                });

        var results = await Task.WhenAll(
            RunOp(1),
            RunOp(2),
            RunOp(3));

        Assert.Equal(3, results.Length);
        Assert.Equal(1, maxConcurrentOperations);
    }

    [Fact]
    public async Task PauseDuringTick_CompletesCurrentStepAndDoesNotDeadlock()
    {
        var projectId = Guid.NewGuid();
        var instanceId = Guid.NewGuid();

        var store = new TestLifecycleInstanceStore();

        using var factory = new BlockingStepModelFactory("blocking-model");

        var runtime = new SimulationRuntime(
            new[] { factory },
            store,
            new AuditStub(),
            new FixedTimeProvider(),
            NullLogger<SimulationRuntime>.Instance);

        var running = SimulatorInstance.CreateReady(
            instanceId,
            projectId,
            "blocking-model",
            "tank-sync",
            new Dictionary<string, double>())
            .Start(1);

        store.Seed(running);

        // Initialize the runtime model and start the instance.
        await runtime.RunExclusiveAsync<bool>(
            projectId,
            instanceId,
            _ =>
            {
                runtime.ApplyUnderLock(
                    running,
                    LifecycleOperation.Start);

                return Task.FromResult(true);
            });

        var model = factory.LatestModel!;

        // Start a tick. Its Step method will block until explicitly released.
        var tickTask = Task.Run(async () =>
            await runtime.ExecuteTickAsync(
                projectId,
                instanceId,
                dtSeconds: 1.0));

        // Wait until the model enters Step.
        await model.StepEntered.WaitAsync(
            TimeSpan.FromSeconds(2));

        // Request pause while the tick is still executing.
        var paused = running.Pause(2);

        var pauseTask = runtime.RunExclusiveAsync<bool>(
            projectId,
            instanceId,
            _ =>
            {
                runtime.ApplyUnderLock(
                    paused,
                    LifecycleOperation.Pause);

                return Task.FromResult(true);
            });

        try
        {
            // Pause must wait for the currently executing tick.
            Assert.False(pauseTask.IsCompleted);
        }
        finally
        {
            // Allow the current Step to finish.
            model.ReleaseStep.Release();
        }

        // Both operations must complete without deadlocking.
        var tickOutput = await tickTask.WaitAsync(
            TimeSpan.FromSeconds(5));

        await pauseTask.WaitAsync(
            TimeSpan.FromSeconds(5));

        Assert.NotNull(tickOutput);

        // After pause has been applied, another tick must not execute.
        var nextOutput = await runtime.ExecuteTickAsync(
            projectId,
            instanceId,
            dtSeconds: 1.0);

        Assert.Null(nextOutput);
    }

    private sealed class TestLifecycleInstanceStore : ILifecycleInstanceStore
    {
        private readonly ConcurrentDictionary<
            (Guid ProjectId, Guid InstanceId),
            SimulatorInstance> _items = new();

        private readonly object _sync = new();

        public void Seed(SimulatorInstance instance)
            => _items[(instance.ProjectId, instance.Id)] = instance;

        public Task<SimulatorInstance?> GetAsync(
            Guid projectId,
            Guid instanceId,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();

            _items.TryGetValue(
                (projectId, instanceId),
                out var item);

            return Task.FromResult(item);
        }

        public Task<bool> TryUpdateAsync(
            SimulatorInstance updated,
            int expectedStateVersion,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();

            lock (_sync)
            {
                var key = (updated.ProjectId, updated.Id);

                if (!_items.TryGetValue(key, out var current))
                    return Task.FromResult(false);

                if (current.StateVersion != expectedStateVersion)
                    return Task.FromResult(false);

                _items[key] = updated;

                return Task.FromResult(true);
            }
        }
    }

    private sealed class BlockingStepModelFactory :
        ISimulatorModelFactory,
        IDisposable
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

        public ISimulatorModel Create(
            IReadOnlyDictionary<string, double> parameters)
        {
            LatestModel?.Dispose();

            LatestModel = new BlockingStepModel();

            return LatestModel;
        }

        public void Dispose()
        {
            LatestModel?.Dispose();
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
            {
                throw new TimeoutException(
                    "Timed out waiting to release step.");
            }

            return Array.Empty<TagSample>();
        }

        public CommandResult HandleCommand(
            string commandId,
            IReadOnlyDictionary<string, SimulatorValue> args)
        {
            throw new NotSupportedException(
                "Commands are not tested in this concurrency test model.");
        }

        public void Dispose()
        {
            StepEntered.Dispose();
            ReleaseStep.Dispose();
        }
    }
}

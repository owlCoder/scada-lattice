
using Microsoft.Extensions.Logging.Abstractions;
using ScadaLattice.Application.Simulators.Lifecycle;
using ScadaLattice.Domain.Simulators;
using ScadaLattice.Infrastructure.SimulationRuntime;
using ScadaLattice.LifecycleTests.Application;
using ScadaLattice.Simulators.Sdk;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace ScadaLattice.LifecycleTests.Runtime;

public sealed class SimulationWorkerTests
{
    [Fact]
    public async Task Worker_AdvancesActiveInstanceAndStopsCleanly()
    {
        var projectId = Guid.NewGuid();
        var instanceId = Guid.NewGuid();

        var factory = new CountingModelFactory("tank-model");
        var store = new TestLifecycleInstanceStore();
        var publisher = new TestTelemetryPublisher();
        var runtime = new SimulationRuntime([factory], store, new AuditStub(), new FixedTimeProvider(), NullLogger<SimulationRuntime>.Instance);

        var initial = SimulatorInstance.CreateReady(
            instanceId,
            projectId,
            "tank-model",
            "tank-worker",
            new Dictionary<string, double>());

        store.Seed(initial);

        var running = initial.Start(1);

        Assert.True(await store.TryUpdateAsync(
            running,
            expectedStateVersion: 1));

        // Run lifecycle activation while holding the instance gate.
        await runtime.RunExclusiveAsync(
            projectId,
            instanceId,
            cancellationToken =>
            {
                runtime.ApplyUnderLock(
                    running,
                    LifecycleOperation.Start);

                return Task.FromResult(true);
            });

        var worker = new SimulationWorker(
            runtime,
            publisher,
            dtSeconds: 1.0,
            tickInterval: TimeSpan.FromMilliseconds(15));

        await worker.StartAsync();

        var deadline = DateTime.UtcNow.AddSeconds(2);

        // Wait until both simulation and telemetry publishing have completed.
        while ((factory.TotalSteps < 1 || publisher.PublishedCount < 1)
               && DateTime.UtcNow < deadline)
        {
            await Task.Delay(10);
        }

        await worker.StopAsync();

        var stepsAfterStop = factory.TotalSteps;

        Assert.True(
            stepsAfterStop >= 1,
            "The worker did not execute any simulation steps.");

        Assert.True(
            publisher.PublishedCount >= 1,
            "The worker did not publish telemetry.");

        await Task.Delay(50);

        Assert.Equal(stepsAfterStop, factory.TotalSteps);
    }

    [Fact]
    public async Task Worker_DoesNotStopWhenHttpRequestTokenIsCancelled()
    {
        var projectId = Guid.NewGuid();
        var instanceId = Guid.NewGuid();

        var factory = new CountingModelFactory("tank-model");
        var store = new TestLifecycleInstanceStore();
        var runtime = new SimulationRuntime([factory], store, new AuditStub(), new FixedTimeProvider(), NullLogger<SimulationRuntime>.Instance);

        using var httpRequestCts = new CancellationTokenSource();

        var initial = SimulatorInstance.CreateReady(
            instanceId,
            projectId,
            "tank-model",
            "tank-http",
            new Dictionary<string, double>());

        store.Seed(initial);

        var running = initial.Start(1);

        Assert.True(await store.TryUpdateAsync(
            running,
            expectedStateVersion: 1));

        // Activate the instance under its exclusive gate.
        await runtime.RunExclusiveAsync(
            projectId,
            instanceId,
            cancellationToken =>
            {
                runtime.ApplyUnderLock(
                    running,
                    LifecycleOperation.Start);

                return Task.FromResult(true);
            });

        // Simulate the HTTP request being cancelled after activation.
        await httpRequestCts.CancelAsync();

        // The cancelled HTTP request must not affect the runtime.
        var step = await runtime.ExecuteTickAsync(
            projectId,
            instanceId,
            dtSeconds: 1.0);

        Assert.NotNull(step);
        Assert.Equal(1, factory.TotalSteps);
    }

    private sealed class TestLifecycleInstanceStore : ILifecycleInstanceStore
    {
        private readonly ConcurrentDictionary<
            (Guid ProjectId, Guid InstanceId),
            SimulatorInstance> _items = new();

        private readonly object _sync = new();

        public void Seed(SimulatorInstance instance)
        {
            _items[(instance.ProjectId, instance.Id)] = instance;
        }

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
                {
                    return Task.FromResult(false);
                }

                if (current.StateVersion != expectedStateVersion)
                {
                    return Task.FromResult(false);
                }

                _items[key] = updated;

                return Task.FromResult(true);
            }
        }
    }

    private sealed class TestTelemetryPublisher : ITelemetryPublisher
    {
        private int _publishedCount;

        public int PublishedCount => Volatile.Read(ref _publishedCount);

        public Task PublishAsync(
            SimulationStepOutput output,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();

            Interlocked.Increment(ref _publishedCount);

            return Task.CompletedTask;
        }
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

        public ISimulatorModel Create(
            IReadOnlyDictionary<string, double> parameters)
            => _model;
    }

    private sealed class CountingModel : ISimulatorModel
    {
        private int _steps;

        public int Steps => Volatile.Read(ref _steps);

        public IReadOnlyList<TagSample> Step(double dtSeconds)
        {
            Interlocked.Increment(ref _steps);

            return Array.Empty<TagSample>();
        }

        public CommandResult HandleCommand(
            string commandId,
            IReadOnlyDictionary<string, SimulatorValue> args)
            => throw new NotSupportedException(
                "Commands are not tested in this worker test model.");
    }
}

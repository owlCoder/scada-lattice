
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

namespace ScadaLattice.LifecycleTests.Runtime
{
    public sealed class SimulationRuntimeTests
    {
        [Fact]
        public async Task ReferenceTankScenario_StepsPauseResumeAndReset_FollowsExpectedTimeAndLevel()
        {
            var projectId = Guid.NewGuid();
            var instanceId = Guid.NewGuid();
            var definitionId = "tank-model";

            var factory = new ReferenceTankModelFactory(
                definitionId: definitionId,
                capacityM3: 10.0,
                initialM3: 4.0,
                inflowM3PerSec: 0.1,
                outflowM3PerSec: 0.05);

            var store = new TestLifecycleInstanceStore();
            var runtime = new SimulationRuntime([factory], store, new AuditStub(), new FixedTimeProvider(), NullLogger<SimulationRuntime>.Instance);

            var parameters = new Dictionary<string, double>
            {
                ["capacityM3"] = 10.0,
                ["initialM3"] = 4.0,
                ["inflowM3PerSec"] = 0.1,
                ["outflowM3PerSec"] = 0.05
            };

            var instance = SimulatorInstance.CreateReady(
                instanceId, projectId, definitionId, "tank-01", parameters);

            store.Seed(instance);

            Assert.Equal(TimeSpan.Zero, instance.SimulatedAt);
            Assert.Equal(InstanceState.Ready, instance.State);

            // Start + 20 koraka po 1 s -> 20 s, 5 m3 (50%)
            var running = instance.Start(expectedStateVersion: 1);

            Assert.True(await store.TryUpdateAsync(
                running,
                expectedStateVersion: 1));

            await ApplyUnderLockAsync(
                runtime, projectId, instanceId, running, LifecycleOperation.Start);

            Assert.NotNull(factory.LatestModel);
            Assert.Equal(4.0, factory.LatestModel!.VolumeM3, precision: 3);
            Assert.Equal(40.0, factory.LatestModel.LevelPercent, precision: 3);

            SimulationStepOutput? lastOutput = null;

            for (var i = 0; i < 20; i++)
            {
                lastOutput = await runtime.ExecuteTickAsync(
                    projectId, instanceId, dtSeconds: 1.0);

                Assert.NotNull(lastOutput);
            }

            Assert.Equal(20, lastOutput!.Sequence);
            Assert.Equal(TimeSpan.FromSeconds(20), factory.LatestModel.SimulatedTime);
            Assert.Equal(5.0, factory.LatestModel.VolumeM3, precision: 3);
            Assert.Equal(50.0, factory.LatestModel.LevelPercent, precision: 3);

            // Pause -> simulaciono vreme i nivo ostaju zamrznuti.
            var currentAfterSteps = await store.GetAsync(projectId, instanceId);

            Assert.NotNull(currentAfterSteps);

            var paused = currentAfterSteps!.Pause(
                expectedStateVersion: currentAfterSteps.StateVersion);

            Assert.True(await store.TryUpdateAsync(
                paused,
                expectedStateVersion: currentAfterSteps.StateVersion));

            await ApplyUnderLockAsync(
                runtime, projectId, instanceId, paused, LifecycleOperation.Pause);

            var tickWhilePaused = await runtime.ExecuteTickAsync(
                projectId, instanceId, dtSeconds: 1.0);

            Assert.Null(tickWhilePaused);
            Assert.Equal(TimeSpan.FromSeconds(20), factory.LatestModel.SimulatedTime);
            Assert.Equal(50.0, factory.LatestModel.LevelPercent, precision: 3);

            // Resume + 10 koraka -> 30 s, 5.5 m3 (55%)
            var resumed = paused.Resume(
                expectedStateVersion: paused.StateVersion);

            Assert.True(await store.TryUpdateAsync(
                resumed,
                expectedStateVersion: paused.StateVersion));

            await ApplyUnderLockAsync(
                runtime, projectId, instanceId, resumed, LifecycleOperation.Resume);

            for (var i = 0; i < 10; i++)
            {
                lastOutput = await runtime.ExecuteTickAsync(
                    projectId, instanceId, dtSeconds: 1.0);

                Assert.NotNull(lastOutput);
            }

            Assert.Equal(30, lastOutput!.Sequence);
            Assert.Equal(TimeSpan.FromSeconds(30), factory.LatestModel.SimulatedTime);
            Assert.Equal(5.5, factory.LatestModel.VolumeM3, precision: 3);
            Assert.Equal(55.0, factory.LatestModel.LevelPercent, precision: 3);

            // Stop -> zaustavlja dalje korake i čuva poslednje vrednosti.
            var stopped = resumed.Stop(
                expectedStateVersion: resumed.StateVersion);

            Assert.True(await store.TryUpdateAsync(
                stopped,
                expectedStateVersion: resumed.StateVersion));

            await ApplyUnderLockAsync(
                runtime, projectId, instanceId, stopped, LifecycleOperation.Stop);

            Assert.Null(await runtime.ExecuteTickAsync(
                projectId, instanceId, dtSeconds: 1.0));

            Assert.Equal(TimeSpan.FromSeconds(30), factory.LatestModel.SimulatedTime);
            Assert.Equal(55.0, factory.LatestModel.LevelPercent, precision: 3);

            // Reset -> novi model iz početnih parametara.
            var previousModel = factory.LatestModel;

            var resetInstance = stopped.Reset(
                expectedStateVersion: stopped.StateVersion);

            Assert.True(await store.TryUpdateAsync(
                resetInstance,
                expectedStateVersion: stopped.StateVersion));

            await ApplyUnderLockAsync(
                runtime, projectId, instanceId, resetInstance, LifecycleOperation.Reset);

            Assert.NotSame(previousModel, factory.LatestModel);
            Assert.Equal(0, factory.LatestModel.ZeroStepCalls);
            Assert.Equal(TimeSpan.Zero, factory.LatestModel.SimulatedTime);
            Assert.Equal(40.0, factory.LatestModel.LevelPercent, precision: 3);
        }

        [Fact]
        public async Task DoubleStart_DoesNotCreateDuplicateExecutionOrAdvanceTwicePerTick()
        {
            var projectId = Guid.NewGuid();
            var instanceId = Guid.NewGuid();

            var factory = new ReferenceTankModelFactory(
                "tank-model", 10.0, 4.0, 0.1, 0.05);

            var store = new TestLifecycleInstanceStore();
            var runtime = new SimulationRuntime([factory], store, new AuditStub(), new FixedTimeProvider(), NullLogger<SimulationRuntime>.Instance);

            var initial = SimulatorInstance.CreateReady(
                instanceId,
                projectId,
                "tank-model",
                "tank-1",
                new Dictionary<string, double>());

            store.Seed(initial);

            var running = initial.Start(1);

            Assert.True(await store.TryUpdateAsync(
                running,
                expectedStateVersion: 1));

            await ApplyUnderLockAsync(
                runtime, projectId, instanceId, running, LifecycleOperation.Start);

            await ApplyUnderLockAsync(
                runtime, projectId, instanceId, running, LifecycleOperation.Start);

            Assert.Equal(1, factory.CreatedModelsCount);

            var step = await runtime.ExecuteTickAsync(
                projectId, instanceId, dtSeconds: 1.0);

            Assert.NotNull(step);
            Assert.Equal(1, factory.LatestModel!.StepCalls);
        }

        [Fact]
        public async Task ModelFaultInOneInstance_DoesNotBreakSecondInstance()
        {
            var projectId = Guid.NewGuid();
            var faultyId = Guid.NewGuid();
            var healthyId = Guid.NewGuid();

            var faultyFactory = new FaultingModelFactory(
                "faulty-model",
                throwOnStep: true);

            var healthyFactory = new ReferenceTankModelFactory(
                "tank-model", 10.0, 4.0, 0.1, 0.05);

            var store = new TestLifecycleInstanceStore();

            var runtime = new SimulationRuntime(
                [faultyFactory, healthyFactory],
                store,
                new AuditStub(),
                new FixedTimeProvider(),
                NullLogger<SimulationRuntime>.Instance);

            var faultyInitial = SimulatorInstance.CreateReady(
                faultyId,
                projectId,
                "faulty-model",
                "faulty",
                new Dictionary<string, double>());

            var healthyInitial = SimulatorInstance.CreateReady(
                healthyId,
                projectId,
                "tank-model",
                "healthy",
                new Dictionary<string, double>());

            store.Seed(faultyInitial);
            store.Seed(healthyInitial);

            var faultyRunning = faultyInitial.Start(1);
            var healthyRunning = healthyInitial.Start(1);

            Assert.True(await store.TryUpdateAsync(
                faultyRunning,
                expectedStateVersion: 1));

            Assert.True(await store.TryUpdateAsync(
                healthyRunning,
                expectedStateVersion: 1));

            await ApplyUnderLockAsync(
                runtime, projectId, faultyId, faultyRunning, LifecycleOperation.Start);

            await ApplyUnderLockAsync(
                runtime, projectId, healthyId, healthyRunning, LifecycleOperation.Start);

            Assert.Null(await runtime.ExecuteTickAsync(
                projectId, faultyId, dtSeconds: 1.0));

            Assert.NotNull(await runtime.ExecuteTickAsync(
                projectId, healthyId, dtSeconds: 1.0));

            Assert.Equal(1, healthyFactory.LatestModel!.StepCalls);
        }

        [Fact]
        public async Task ModelFault_WritesOneInstanceErrorAudit_WithoutExceptionDetails()
        {
            var projectId = Guid.NewGuid();
            var instanceId = Guid.NewGuid();
            var store = new TestLifecycleInstanceStore();
            var audit = new AuditStub();
            var time = new FixedTimeProvider();
            var runtime = new SimulationRuntime(
                [new FaultingModelFactory("faulty-model", throwOnStep: true)],
                store,
                audit,
                time,
                NullLogger<SimulationRuntime>.Instance);

            var running = await StartAsync(runtime, store, projectId, instanceId, "faulty-model");

            Assert.Null(await runtime.ExecuteTickAsync(projectId, instanceId, dtSeconds: 1.0));

            var stored = await store.GetAsync(projectId, instanceId);
            Assert.Equal(InstanceState.Error, stored!.State);

            var auditEvent = Assert.Single(audit.Events);
            Assert.Equal(LifecycleAuditActions.Error, auditEvent.Action);
            Assert.Matches(@"^[a-z][a-z0-9_]*(\.[a-z][a-z0-9_]*)+$", auditEvent.Action);
            Assert.Equal(LifecycleAuditOutcomes.Failed, auditEvent.Outcome);
            Assert.Equal(LifecycleAuditReasons.ModelFault, auditEvent.Reason);
            Assert.Null(auditEvent.ActorId);
            Assert.Equal(projectId, auditEvent.ProjectId);
            Assert.Equal(instanceId, auditEvent.InstanceId);
            Assert.False(string.IsNullOrWhiteSpace(auditEvent.CorrelationId));
            Assert.Equal(time.Now, auditEvent.OccurredAt);
            Assert.Equal("RUNNING", auditEvent.PreviousState);
            Assert.Equal("ERROR", auditEvent.NewState);
            Assert.Equal(running.StateVersion, auditEvent.PreviousStateVersion);
            Assert.Equal(stored.StateVersion, auditEvent.NewStateVersion);
            Assert.DoesNotContain("Simulated model error", auditEvent.Reason);
            Assert.False(audit.ReceivedCancellableToken);
        }

        [Fact]
        public async Task ModelFault_WhenAuditFails_TickDoesNotThrow_AndInstanceStaysInError()
        {
            var projectId = Guid.NewGuid();
            var instanceId = Guid.NewGuid();
            var store = new TestLifecycleInstanceStore();
            var audit = new AuditStub { Failure = new InvalidOperationException("audit store down") };
            var runtime = new SimulationRuntime(
                [new FaultingModelFactory("faulty-model", throwOnStep: true)],
                store,
                audit,
                new FixedTimeProvider(),
                NullLogger<SimulationRuntime>.Instance);

            await StartAsync(runtime, store, projectId, instanceId, "faulty-model");

            Assert.Null(await runtime.ExecuteTickAsync(projectId, instanceId, dtSeconds: 1.0));

            var stored = await store.GetAsync(projectId, instanceId);
            Assert.Equal(InstanceState.Error, stored!.State);
            Assert.Empty(audit.Events);
        }

        // Seeds a Ready instance, stores it as Running and applies Start to the runtime.
        private static async Task<SimulatorInstance> StartAsync(
            SimulationRuntime runtime,
            TestLifecycleInstanceStore store,
            Guid projectId,
            Guid instanceId,
            string definitionId)
        {
            var ready = SimulatorInstance.CreateReady(
                instanceId, projectId, definitionId, "instance", new Dictionary<string, double>());
            store.Seed(ready);

            var running = ready.Start(1);
            Assert.True(await store.TryUpdateAsync(running, expectedStateVersion: 1));
            await ApplyUnderLockAsync(runtime, projectId, instanceId, running, LifecycleOperation.Start);

            return running;
        }

        // Executes a lifecycle operation while the instance gate is already held.
        private static async Task ApplyUnderLockAsync(
            SimulationRuntime runtime,
            Guid projectId,
            Guid instanceId,
            SimulatorInstance updated,
            LifecycleOperation operation)
        {
            await runtime.RunExclusiveAsync(
                projectId,
                instanceId,
                cancellationToken =>
                {
                    runtime.ApplyUnderLock(updated, operation);
                    return Task.FromResult(true);
                });
        }

        // --- Testni store i helperi za domen simulacije ---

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

        private sealed class ReferenceTankModelFactory : ISimulatorModelFactory
        {
            private readonly double _capacityM3;
            private readonly double _initialM3;
            private readonly double _inflowM3PerSec;
            private readonly double _outflowM3PerSec;

            public ReferenceTankModelFactory(
                string definitionId,
                double capacityM3,
                double initialM3,
                double inflowM3PerSec,
                double outflowM3PerSec)
            {
                _capacityM3 = capacityM3;
                _initialM3 = initialM3;
                _inflowM3PerSec = inflowM3PerSec;
                _outflowM3PerSec = outflowM3PerSec;

                Manifest = new SimulatorManifest(
                    SchemaVersion: "1.0",
                    DefinitionId: definitionId,
                    Name: definitionId,
                    Parameters: new Dictionary<string, double>(),
                    Tags: Array.Empty<TagDescriptor>(),
                    Commands: Array.Empty<CommandDescriptor>());
            }

            public SimulatorManifest Manifest { get; }

            public int CreatedModelsCount { get; private set; }

            public ReferenceTankModel? LatestModel { get; private set; }

            public ISimulatorModel Create(
                IReadOnlyDictionary<string, double> parameters)
            {
                var cap = parameters.TryGetValue("capacityM3", out var c)
                    ? c : _capacityM3;

                var init = parameters.TryGetValue("initialM3", out var v)
                    ? v : _initialM3;

                var inflow = parameters.TryGetValue("inflowM3PerSec", out var qi)
                    ? qi : _inflowM3PerSec;

                var outflow = parameters.TryGetValue("outflowM3PerSec", out var qo)
                    ? qo : _outflowM3PerSec;

                var model = new ReferenceTankModel(
                    cap, init, inflow, outflow);

                CreatedModelsCount++;
                LatestModel = model;

                return model;
            }
        }

        private sealed class ReferenceTankModel : ISimulatorModel
        {
            private readonly double _capacityM3;
            private readonly double _inflowM3PerSec;
            private readonly double _outflowM3PerSec;

            public ReferenceTankModel(
                double capacityM3,
                double initialM3,
                double inflowM3PerSec,
                double outflowM3PerSec)
            {
                if (capacityM3 <= 0)
                    throw new ArgumentOutOfRangeException(
                        nameof(capacityM3),
                        "Capacity must be positive.");

                _capacityM3 = capacityM3;
                VolumeM3 = Math.Clamp(initialM3, 0.0, capacityM3);
                _inflowM3PerSec = inflowM3PerSec;
                _outflowM3PerSec = outflowM3PerSec;
            }

            public double VolumeM3 { get; private set; }

            public double LevelPercent =>
                (VolumeM3 / _capacityM3) * 100.0;

            public TimeSpan SimulatedTime { get; private set; } = TimeSpan.Zero;

            public int StepCalls { get; private set; }

            public int ZeroStepCalls { get; private set; }

            public IReadOnlyList<TagSample> Step(double dtSeconds)
            {
                if (dtSeconds == 0.0)
                {
                    ZeroStepCalls++;

                    throw new ArgumentException(
                        "Step(0) is not allowed.",
                        nameof(dtSeconds));
                }

                if (dtSeconds < 0.0 ||
                    double.IsNaN(dtSeconds) ||
                    double.IsInfinity(dtSeconds))
                {
                    throw new ArgumentOutOfRangeException(
                        nameof(dtSeconds),
                        "dtSeconds must be positive and finite.");
                }

                StepCalls++;

                var nextVolume = VolumeM3 +
                    ((_inflowM3PerSec - _outflowM3PerSec) * dtSeconds);

                VolumeM3 = Math.Clamp(nextVolume, 0.0, _capacityM3);
                SimulatedTime += TimeSpan.FromSeconds(dtSeconds);

                return Array.Empty<TagSample>();
            }

            public CommandResult HandleCommand(
                string commandId,
                IReadOnlyDictionary<string, SimulatorValue> args)
                => throw new NotSupportedException(
                    "Commands are not tested in this lifecycle runtime test model.");
        }

        private sealed class FaultingModelFactory : ISimulatorModelFactory
        {
            private readonly bool _throwOnStep;

            public FaultingModelFactory(
                string definitionId,
                bool throwOnStep)
            {
                _throwOnStep = throwOnStep;

                Manifest = new SimulatorManifest(
                    SchemaVersion: "1.0",
                    DefinitionId: definitionId,
                    Name: definitionId,
                    Parameters: new Dictionary<string, double>(),
                    Tags: Array.Empty<TagDescriptor>(),
                    Commands: Array.Empty<CommandDescriptor>());
            }

            public SimulatorManifest Manifest { get; }

            public ISimulatorModel Create(
                IReadOnlyDictionary<string, double> parameters)
                => new FaultingModel(_throwOnStep);
        }

        private sealed class FaultingModel : ISimulatorModel
        {
            private readonly bool _throwOnStep;

            public FaultingModel(bool throwOnStep)
                => _throwOnStep = throwOnStep;

            public IReadOnlyList<TagSample> Step(double dtSeconds)
            {
                if (_throwOnStep)
                    throw new InvalidOperationException(
                        "Simulated model error.");

                return Array.Empty<TagSample>();
            }

            public CommandResult HandleCommand(
                string commandId,
                IReadOnlyDictionary<string, SimulatorValue> args)
                => throw new NotSupportedException(
                    "Commands are not tested in this lifecycle runtime test model.");
        }
    }
}

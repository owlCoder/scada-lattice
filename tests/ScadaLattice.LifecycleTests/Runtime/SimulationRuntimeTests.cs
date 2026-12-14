using ScadaLattice.Domain.Simulators;
using ScadaLattice.Infrastructure.SimulationRuntime;
using ScadaLattice.Simulators.Sdk;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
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

            var runtime = new SimulationRuntime([factory]);

            var parameters = new Dictionary<string, double>
            {
                ["capacityM3"] = 10.0,
                ["initialM3"] = 4.0,
                ["inflowM3PerSec"] = 0.1,
                ["outflowM3PerSec"] = 0.05
            };

            var instance = SimulatorInstance.CreateReady(
                instanceId, projectId, definitionId, "tank-01", parameters);

            Assert.Equal(TimeSpan.Zero, instance.SimulatedAt);
            Assert.Equal(InstanceState.Ready, instance.State);

            // Start + 20 koraka po 1 s -> 20 s, 5 m3 (50%)
            var running = instance.Start(expectedStateVersion: 1);
            await runtime.ApplyAsync(running, LifecycleOperation.Start);

            Assert.NotNull(factory.LatestModel);
            Assert.Equal(4.0, factory.LatestModel!.VolumeM3, precision: 3);
            Assert.Equal(40.0, factory.LatestModel.LevelPercent, precision: 3);

            for (var i = 0; i < 20; i++)
            {
                var ticked = await runtime.ExecuteTickAsync(projectId, instanceId, dtSeconds: 1.0);
                Assert.True(ticked);
            }

            Assert.Equal(TimeSpan.FromSeconds(20), factory.LatestModel.SimulatedTime);
            Assert.Equal(5.0, factory.LatestModel.VolumeM3, precision: 3);
            Assert.Equal(50.0, factory.LatestModel.LevelPercent, precision: 3);

            // Pause -> simulaciono vreme i nivo u modelu ostaju zamrznuti (20 s, 50%)
            var paused = running.Pause(expectedStateVersion: 2);
            await runtime.ApplyAsync(paused, LifecycleOperation.Pause);

            var tickWhilePaused = await runtime.ExecuteTickAsync(projectId, instanceId, dtSeconds: 1.0);
            Assert.False(tickWhilePaused);
            Assert.Equal(TimeSpan.FromSeconds(20), factory.LatestModel.SimulatedTime);
            Assert.Equal(50.0, factory.LatestModel.LevelPercent, precision: 3);

            // Resume + 10 koraka -> 30 s, 5.5 m3 (55%)
            var resumed = paused.Resume(expectedStateVersion: 3);
            await runtime.ApplyAsync(resumed, LifecycleOperation.Resume);

            for (var i = 0; i < 10; i++)
            {
                var ticked = await runtime.ExecuteTickAsync(projectId, instanceId, dtSeconds: 1.0);
                Assert.True(ticked);
            }

            Assert.Equal(TimeSpan.FromSeconds(30), factory.LatestModel.SimulatedTime);
            Assert.Equal(5.5, factory.LatestModel.VolumeM3, precision: 3);
            Assert.Equal(55.0, factory.LatestModel.LevelPercent, precision: 3);

            // Stop -> zaustavlja dalje korake i čuva poslednje vrednosti
            var stopped = resumed.Stop(expectedStateVersion: 4);
            await runtime.ApplyAsync(stopped, LifecycleOperation.Stop);

            Assert.False(await runtime.ExecuteTickAsync(projectId, instanceId, dtSeconds: 1.0));
            Assert.Equal(TimeSpan.FromSeconds(30), factory.LatestModel.SimulatedTime);
            Assert.Equal(55.0, factory.LatestModel.LevelPercent, precision: 3);

            // Reset -> novi model iz početnih parametara, isti ID, vreme 0, nivo 40%, bez Step(0)
            var previousModel = factory.LatestModel;
            var resetInstance = stopped.Reset(expectedStateVersion: 5);
            await runtime.ApplyAsync(resetInstance, LifecycleOperation.Reset);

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
            var factory = new ReferenceTankModelFactory("tank-model", 10.0, 4.0, 0.1, 0.05);
            var runtime = new SimulationRuntime([factory]);

            var initial = SimulatorInstance.CreateReady(
                instanceId, projectId, "tank-model", "tank-1", new Dictionary<string, double>());
            var running = initial.Start(1);

            await runtime.ApplyAsync(running, LifecycleOperation.Start);
            await runtime.ApplyAsync(running, LifecycleOperation.Start);

            Assert.Equal(1, factory.CreatedModelsCount);

            await runtime.ExecuteTickAsync(projectId, instanceId, dtSeconds: 1.0);
            Assert.Equal(1, factory.LatestModel!.StepCalls);
        }

        [Fact]
        public async Task ModelFaultInOneInstance_DoesNotBreakSecondInstance()
        {
            var projectId = Guid.NewGuid();
            var faultyId = Guid.NewGuid();
            var healthyId = Guid.NewGuid();

            var faultyFactory = new FaultingModelFactory("faulty-model", throwOnStep: true);
            var healthyFactory = new ReferenceTankModelFactory("tank-model", 10.0, 4.0, 0.1, 0.05);
            var runtime = new SimulationRuntime([faultyFactory, healthyFactory]);

            var faultyRunning = SimulatorInstance.CreateReady(
                faultyId, projectId, "faulty-model", "faulty", new Dictionary<string, double>()).Start(1);
            var healthyRunning = SimulatorInstance.CreateReady(
                healthyId, projectId, "tank-model", "healthy", new Dictionary<string, double>()).Start(1);

            await runtime.ApplyAsync(faultyRunning, LifecycleOperation.Start);
            await runtime.ApplyAsync(healthyRunning, LifecycleOperation.Start);

            Assert.False(await runtime.ExecuteTickAsync(projectId, faultyId, dtSeconds: 1.0));
            Assert.True(await runtime.ExecuteTickAsync(projectId, healthyId, dtSeconds: 1.0));
            Assert.Equal(1, healthyFactory.LatestModel!.StepCalls);
        }

        // --- Testni helperi za domen simulacije ---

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

            public ISimulatorModel Create(IReadOnlyDictionary<string, double> parameters)
            {
                var cap = parameters.TryGetValue("capacityM3", out var c) ? c : _capacityM3;
                var init = parameters.TryGetValue("initialM3", out var v) ? v : _initialM3;
                var inflow = parameters.TryGetValue("inflowM3PerSec", out var qi) ? qi : _inflowM3PerSec;
                var outflow = parameters.TryGetValue("outflowM3PerSec", out var qo) ? qo : _outflowM3PerSec;

                var model = new ReferenceTankModel(cap, init, inflow, outflow);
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
                    throw new ArgumentOutOfRangeException(nameof(capacityM3), "Capacity must be positive.");

                _capacityM3 = capacityM3;
                VolumeM3 = Math.Clamp(initialM3, 0.0, capacityM3);
                _inflowM3PerSec = inflowM3PerSec;
                _outflowM3PerSec = outflowM3PerSec;
            }

            public double VolumeM3 { get; private set; }

            public double LevelPercent => (VolumeM3 / _capacityM3) * 100.0;

            public TimeSpan SimulatedTime { get; private set; } = TimeSpan.Zero;

            public int StepCalls { get; private set; }

            public int ZeroStepCalls { get; private set; }

            public IReadOnlyList<TagSample> Step(double dtSeconds)
            {
                if (dtSeconds == 0.0)
                {
                    ZeroStepCalls++;
                    throw new ArgumentException("Step(0) is not allowed.", nameof(dtSeconds));
                }

                if (dtSeconds < 0.0 || double.IsNaN(dtSeconds) || double.IsInfinity(dtSeconds))
                    throw new ArgumentOutOfRangeException(nameof(dtSeconds), "dtSeconds must be positive and finite.");

                StepCalls++;
                var nextVolume = VolumeM3 + ((_inflowM3PerSec - _outflowM3PerSec) * dtSeconds);
                VolumeM3 = Math.Clamp(nextVolume, 0.0, _capacityM3);
                SimulatedTime += TimeSpan.FromSeconds(dtSeconds);

                return Array.Empty<TagSample>();
            }

            public CommandResult HandleCommand(string commandId, IReadOnlyDictionary<string, SimulatorValue> args)
                => throw new NotSupportedException("Commands are not tested in this lifecycle runtime test model.");
        }

        private sealed class FaultingModelFactory : ISimulatorModelFactory
        {
            private readonly bool _throwOnStep;

            public FaultingModelFactory(string definitionId, bool throwOnStep)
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

            public ISimulatorModel Create(IReadOnlyDictionary<string, double> parameters)
                => new FaultingModel(_throwOnStep);
        }

        private sealed class FaultingModel : ISimulatorModel
        {
            private readonly bool _throwOnStep;

            public FaultingModel(bool throwOnStep) => _throwOnStep = throwOnStep;

            public IReadOnlyList<TagSample> Step(double dtSeconds)
            {
                if (_throwOnStep)
                    throw new InvalidOperationException("Simulated model error.");

                return Array.Empty<TagSample>();
            }

            public CommandResult HandleCommand(string commandId, IReadOnlyDictionary<string, SimulatorValue> args)
                => throw new NotSupportedException("Commands are not tested in this lifecycle runtime test model.");
        }
    }
}

using ScadaLattice.Domain.Simulators;

namespace ScadaLattice.LifecycleTests.Domain;

public sealed class SimulatorLifecycleTests
{
    [Theory]
    [InlineData(InstanceState.Created, LifecycleOperation.Start, null)]
    [InlineData(InstanceState.Created, LifecycleOperation.Pause, null)]
    [InlineData(InstanceState.Created, LifecycleOperation.Resume, null)]
    [InlineData(InstanceState.Created, LifecycleOperation.Stop, null)]
    [InlineData(InstanceState.Created, LifecycleOperation.Reset, null)]
    [InlineData(InstanceState.Ready, LifecycleOperation.Start, InstanceState.Running)]
    [InlineData(InstanceState.Ready, LifecycleOperation.Pause, null)]
    [InlineData(InstanceState.Ready, LifecycleOperation.Resume, null)]
    [InlineData(InstanceState.Ready, LifecycleOperation.Stop, null)]
    [InlineData(InstanceState.Ready, LifecycleOperation.Reset, null)]
    [InlineData(InstanceState.Running, LifecycleOperation.Start, null)]
    [InlineData(InstanceState.Running, LifecycleOperation.Pause, InstanceState.Paused)]
    [InlineData(InstanceState.Running, LifecycleOperation.Resume, null)]
    [InlineData(InstanceState.Running, LifecycleOperation.Stop, InstanceState.Stopped)]
    [InlineData(InstanceState.Running, LifecycleOperation.Reset, null)]
    [InlineData(InstanceState.Paused, LifecycleOperation.Start, null)]
    [InlineData(InstanceState.Paused, LifecycleOperation.Pause, null)]
    [InlineData(InstanceState.Paused, LifecycleOperation.Resume, InstanceState.Running)]
    [InlineData(InstanceState.Paused, LifecycleOperation.Stop, InstanceState.Stopped)]
    [InlineData(InstanceState.Paused, LifecycleOperation.Reset, InstanceState.Ready)]
    [InlineData(InstanceState.Stopped, LifecycleOperation.Start, null)]
    [InlineData(InstanceState.Stopped, LifecycleOperation.Pause, null)]
    [InlineData(InstanceState.Stopped, LifecycleOperation.Resume, null)]
    [InlineData(InstanceState.Stopped, LifecycleOperation.Stop, null)]
    [InlineData(InstanceState.Stopped, LifecycleOperation.Reset, InstanceState.Ready)]
    [InlineData(InstanceState.Error, LifecycleOperation.Start, null)]
    [InlineData(InstanceState.Error, LifecycleOperation.Pause, null)]
    [InlineData(InstanceState.Error, LifecycleOperation.Resume, null)]
    [InlineData(InstanceState.Error, LifecycleOperation.Stop, null)]
    [InlineData(InstanceState.Error, LifecycleOperation.Reset, InstanceState.Ready)]
    public void LifecycleTransition_FollowsStateMatrix(
        InstanceState state,
        LifecycleOperation operation,
        InstanceState? expectedState)
    {
        if (expectedState is null)
        {
            var exception = Assert.Throws<InvalidStateTransitionException>(
                () => SimulatorInstance.GetNextState(state, operation));

            Assert.Equal("STATE_CONFLICT", exception.Code);
            Assert.Equal(state, exception.State);
            Assert.Equal(operation.ToString(), exception.Operation);
        }
        else
        {
            Assert.Equal(
                expectedState.Value,
                SimulatorInstance.GetNextState(state, operation));
        }

        // Registration does not expose a Created snapshot.
        if (state == InstanceState.Created)
        {
            return;
        }

        var instance = CreateInstanceInState(state);
        var originalVersion = instance.StateVersion;
        var originalTime = instance.SimulatedAt;

        if (expectedState is null)
        {
            Assert.Throws<InvalidStateTransitionException>(
                () => ApplyOperation(instance, operation));
        }
        else
        {
            var result = ApplyOperation(instance, operation);

            Assert.NotSame(instance, result);
            Assert.Equal(expectedState.Value, result.State);
            Assert.Equal(originalVersion + 1, result.StateVersion);
            Assert.Equal(
                operation == LifecycleOperation.Reset
                    ? TimeSpan.Zero
                    : originalTime,
                result.SimulatedAt);

            Assert.Equal(instance.Id, result.Id);
            Assert.Equal(instance.ProjectId, result.ProjectId);
            Assert.Equal(instance.DefinitionId, result.DefinitionId);
            Assert.Equal(instance.Name, result.Name);
            Assert.Equal(
                instance.Parameters["capacityM3"],
                result.Parameters["capacityM3"]);
        }

        Assert.Equal(state, instance.State);
        Assert.Equal(originalVersion, instance.StateVersion);
        Assert.Equal(originalTime, instance.SimulatedAt);
    }

    [Fact]
    public void CreateReady_InitializesStateVersionAndTime()
    {
        var instance = CreateInstance();

        Assert.Equal(InstanceState.Ready, instance.State);
        Assert.Equal(1, instance.StateVersion);
        Assert.Equal(TimeSpan.Zero, instance.SimulatedAt);
    }

    [Fact]
    public void Start_RejectsStaleStateVersion()
    {
        var instance = CreateInstance();

        var exception = Assert.Throws<StateVersionConflictException>(
            () => instance.Start(2));

        Assert.Equal("STATE_VERSION_CONFLICT", exception.Code);
        Assert.Equal(2, exception.ExpectedStateVersion);
        Assert.Equal(1, exception.ActualStateVersion);
        Assert.Equal(InstanceState.Ready, instance.State);
        Assert.Equal(1, instance.StateVersion);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Start_RejectsNonPositiveStateVersion(int version)
    {
        var instance = CreateInstance();

        var exception = Assert.Throws<InvalidInstanceException>(
            () => instance.Start(version));

        Assert.Equal("expectedStateVersion", exception.Field);
        Assert.Equal(InstanceState.Ready, instance.State);
        Assert.Equal(1, instance.StateVersion);
    }

    [Fact]
    public void Start_RejectsRepeatedStartWithCurrentVersion()
    {
        var running = CreateInstance().Start(1);

        Assert.Throws<InvalidStateTransitionException>(
            () => running.Start(running.StateVersion));

        Assert.Equal(InstanceState.Running, running.State);
        Assert.Equal(2, running.StateVersion);
    }

    [Fact]
    public void Pause_RejectsStaleVersion()
    {
        var running = CreateInstance().Start(1);

        Assert.Throws<StateVersionConflictException>(
            () => running.Pause(1));

        Assert.Equal(InstanceState.Running, running.State);
        Assert.Equal(2, running.StateVersion);
    }

    [Fact]
    public void AdvanceTime_AdvancesWithoutChangingStateVersion()
    {
        var running = CreateInstance().Start(1);

        var advanced = running
            .AdvanceTime(TimeSpan.FromSeconds(1))
            .AdvanceTime(TimeSpan.FromSeconds(2));

        Assert.Equal(TimeSpan.FromSeconds(3), advanced.SimulatedAt);
        Assert.Equal(running.StateVersion, advanced.StateVersion);
        Assert.Equal(InstanceState.Running, advanced.State);
        Assert.Equal(TimeSpan.Zero, running.SimulatedAt);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void AdvanceTime_RejectsNonPositiveElapsedTime(int seconds)
    {
        var running = CreateInstance().Start(1);

        Assert.Throws<ArgumentOutOfRangeException>(
            () => running.AdvanceTime(TimeSpan.FromSeconds(seconds)));

        Assert.Equal(TimeSpan.Zero, running.SimulatedAt);
    }

    [Theory]
    [InlineData(InstanceState.Ready)]
    [InlineData(InstanceState.Paused)]
    [InlineData(InstanceState.Stopped)]
    [InlineData(InstanceState.Error)]
    public void AdvanceTime_RejectsNonRunningState(InstanceState state)
    {
        var instance = CreateInstanceInState(state);
        var originalTime = instance.SimulatedAt;

        Assert.Throws<InvalidStateTransitionException>(
            () => instance.AdvanceTime(TimeSpan.FromSeconds(1)));

        Assert.Equal(originalTime, instance.SimulatedAt);
    }

    [Fact]
    public void Lifecycle_PreservesTimeUntilReset()
    {
        var ready = CreateInstance();
        var running = ready.Start(1)
            .AdvanceTime(TimeSpan.FromSeconds(20));

        var paused = running.Pause(2);

        Assert.Equal(TimeSpan.FromSeconds(20), paused.SimulatedAt);
        Assert.Equal(3, paused.StateVersion);

        var resumed = paused.Resume(3)
            .AdvanceTime(TimeSpan.FromSeconds(10));

        Assert.Equal(TimeSpan.FromSeconds(30), resumed.SimulatedAt);
        Assert.Equal(4, resumed.StateVersion);

        var stopped = resumed.Stop(4);

        Assert.Equal(TimeSpan.FromSeconds(30), stopped.SimulatedAt);
        Assert.Equal(5, stopped.StateVersion);

        var reset = stopped.Reset(5);

        Assert.Equal(InstanceState.Ready, reset.State);
        Assert.Equal(TimeSpan.Zero, reset.SimulatedAt);
        Assert.Equal(6, reset.StateVersion);
        Assert.Equal(ready.Id, reset.Id);
        Assert.Equal(ready.ProjectId, reset.ProjectId);
    }

    [Fact]
    public void RecordCommandApplied_IncrementsVersionWithoutChangingStateOrTime()
    {
        var running = CreateInstance().Start(1)
            .AdvanceTime(TimeSpan.FromSeconds(5));

        var result = running.RecordCommandApplied(2);

        Assert.Equal(InstanceState.Running, result.State);
        Assert.Equal(3, result.StateVersion);
        Assert.Equal(TimeSpan.FromSeconds(5), result.SimulatedAt);
        Assert.Equal(2, running.StateVersion);

        Assert.Throws<StateVersionConflictException>(
            () => result.Pause(2));
    }

    [Theory]
    [InlineData(InstanceState.Ready)]
    [InlineData(InstanceState.Paused)]
    [InlineData(InstanceState.Stopped)]
    [InlineData(InstanceState.Error)]
    public void RecordCommandApplied_RejectsNonRunningState(InstanceState state)
    {
        var instance = CreateInstanceInState(state);

        Assert.Throws<InvalidStateTransitionException>(
            () => instance.RecordCommandApplied(instance.StateVersion));
    }

    [Fact]
    public void MarkError_PreservesTimeAndAllowsReset()
    {
        var running = CreateInstance().Start(1)
            .AdvanceTime(TimeSpan.FromSeconds(5));

        var error = running.MarkError(2);

        Assert.Equal(InstanceState.Error, error.State);
        Assert.Equal(3, error.StateVersion);
        Assert.Equal(TimeSpan.FromSeconds(5), error.SimulatedAt);

        var reset = error.Reset(3);

        Assert.Equal(InstanceState.Ready, reset.State);
        Assert.Equal(4, reset.StateVersion);
        Assert.Equal(TimeSpan.Zero, reset.SimulatedAt);
    }

    [Fact]
    public void Parameters_AreProtectedFromExternalChanges()
    {
        var parameters = new Dictionary<string, double>
        {
            ["capacityM3"] = 10
        };

        var ready = CreateInstance(parameters);

        parameters["capacityM3"] = 20;

        Assert.Equal(10d, ready.Parameters["capacityM3"]);

        var exposedParameters =
            Assert.IsAssignableFrom<IDictionary<string, double>>(
                ready.Parameters);

        Assert.Throws<NotSupportedException>(() =>
        {
            exposedParameters["capacityM3"] = 30;
        });

        var reset = ready.Start(1).Stop(2).Reset(3);

        Assert.Equal(10d, reset.Parameters["capacityM3"]);
    }

    private static SimulatorInstance CreateInstance(
        IReadOnlyDictionary<string, double>? parameters = null) =>
        SimulatorInstance.CreateReady(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "tank-model",
            "tank-01",
            parameters ?? new Dictionary<string, double>
            {
                ["capacityM3"] = 10,
                ["initialM3"] = 4
            });

    private static SimulatorInstance CreateInstanceInState(InstanceState state)
    {
        var ready = CreateInstance();

        if (state == InstanceState.Ready)
        {
            return ready;
        }

        var running = ready.Start(1)
            .AdvanceTime(TimeSpan.FromSeconds(5));

        return state switch
        {
            InstanceState.Running => running,
            InstanceState.Paused => running.Pause(2),
            InstanceState.Stopped => running.Stop(2),
            InstanceState.Error => running.MarkError(2),
            _ => throw new ArgumentOutOfRangeException(nameof(state))
        };
    }

    private static SimulatorInstance ApplyOperation(
        SimulatorInstance instance,
        LifecycleOperation operation) =>
        operation switch
        {
            LifecycleOperation.Start =>
                instance.Start(instance.StateVersion),
            LifecycleOperation.Pause =>
                instance.Pause(instance.StateVersion),
            LifecycleOperation.Resume =>
                instance.Resume(instance.StateVersion),
            LifecycleOperation.Stop =>
                instance.Stop(instance.StateVersion),
            LifecycleOperation.Reset =>
                instance.Reset(instance.StateVersion),
            _ => throw new ArgumentOutOfRangeException(nameof(operation))
        };
}

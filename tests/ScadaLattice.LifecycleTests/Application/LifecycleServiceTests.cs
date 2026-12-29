using ScadaLattice.Application.Exceptions;
using ScadaLattice.Application.Simulators;
using ScadaLattice.Application.Simulators.Lifecycle;
using ScadaLattice.Domain.Simulators;

namespace ScadaLattice.LifecycleTests.Application;

public sealed class LifecycleServiceTests
{
    private const string UserId = "operator-1";

    private readonly Guid _projectId = Guid.NewGuid();
    private readonly AuthorizationStub _authorization = new();
    private readonly AuditStub _audit = new();
    private readonly InstanceStoreFake _store = new();
    private readonly RuntimeFake _runtime = new();
    private readonly LifecycleHandler _handler;

    public LifecycleServiceTests()
    {
        _handler = new LifecycleHandler(
            new CurrentUserStub(UserId),
            new CorrelationStub(),
            _authorization,
            _audit,
            _store,
            _runtime,
            new FixedTimeProvider());
    }

    [Fact]
    public async Task Start_FromReady_StoresAndActivatesRunningState()
    {
        var ready = Seed(Ready());

        var result = await _handler.HandleAsync(Command(ready, 1), LifecycleOperation.Start);

        Assert.Equal(ready.Id, result.InstanceId);
        Assert.Equal(InstanceState.Running, result.State);
        Assert.Equal(2, result.StateVersion);
        Assert.Equal(TimeSpan.Zero, result.SimulatedAt);

        var stored = _store.Stored(ready.Id)!;
        Assert.Equal(InstanceState.Running, stored.State);
        Assert.Equal(2, stored.StateVersion);
        Assert.Equal((ready.Id, LifecycleOperation.Start), Assert.Single(_runtime.Applied));
        Assert.Equal(1, _runtime.ExclusiveCalls);

        var audit = Assert.Single(_audit.Events);
        Assert.Equal(LifecycleAuditOutcomes.Succeeded, audit.Outcome);
        Assert.Null(audit.Reason);
    }

    [Fact]
    public async Task Pause_FromRunning_KeepsSimulationTime()
    {
        var running = Seed(Ready().Start(1).AdvanceTime(TimeSpan.FromSeconds(20)));

        var result = await _handler.HandleAsync(Command(running, 2), LifecycleOperation.Pause);

        Assert.Equal(InstanceState.Paused, result.State);
        Assert.Equal(3, result.StateVersion);
        Assert.Equal(TimeSpan.FromSeconds(20), result.SimulatedAt);
    }

    [Fact]
    public async Task Resume_FromPaused_ReturnsToRunning()
    {
        var paused = Seed(Ready().Start(1).Pause(2));

        var result = await _handler.HandleAsync(Command(paused, 3), LifecycleOperation.Resume);

        Assert.Equal(InstanceState.Running, result.State);
        Assert.Equal(4, result.StateVersion);
    }

    [Fact]
    public async Task Stop_FromRunning_StopsTheInstance()
    {
        var running = Seed(Ready().Start(1));

        var result = await _handler.HandleAsync(Command(running, 2), LifecycleOperation.Stop);

        Assert.Equal(InstanceState.Stopped, result.State);
        Assert.Equal(3, result.StateVersion);
        Assert.Equal((running.Id, LifecycleOperation.Stop), Assert.Single(_runtime.Applied));
    }

    [Fact]
    public async Task Reset_FromPaused_ReturnsReadyWithZeroTime_AndKeepsCountingVersions()
    {
        var paused = Seed(Ready().Start(1).AdvanceTime(TimeSpan.FromSeconds(30)).Pause(2));

        var result = await _handler.HandleAsync(Command(paused, 3), LifecycleOperation.Reset);

        Assert.Equal(InstanceState.Ready, result.State);
        Assert.Equal(4, result.StateVersion);
        Assert.Equal(TimeSpan.Zero, result.SimulatedAt);
        Assert.Equal(paused.Parameters, _store.Stored(paused.Id)!.Parameters);
    }

    [Fact]
    public async Task DisallowedTransition_IsAConflict_WithoutAnyEffect()
    {
        var ready = Seed(Ready());

        var exception = await Assert.ThrowsAsync<InvalidStateTransitionException>(
            () => _handler.HandleAsync(Command(ready, 1), LifecycleOperation.Pause));

        Assert.Equal(InstanceState.Ready, exception.State);
        AssertUnchanged(ready);
        AssertFailedAudit(InvalidStateTransitionException.ErrorCode, "READY", 1);
    }

    [Fact]
    public async Task RepeatedStart_OnRunningInstance_IsAControlledConflict()
    {
        var running = Seed(Ready().Start(1));

        await Assert.ThrowsAsync<InvalidStateTransitionException>(
            () => _handler.HandleAsync(Command(running, 2), LifecycleOperation.Start));

        AssertUnchanged(running);
    }

    [Fact]
    public async Task StaleExpectedVersion_IsAConflict_WithoutAnyEffect()
    {
        var running = Seed(Ready().Start(1));

        var exception = await Assert.ThrowsAsync<StateVersionConflictException>(
            () => _handler.HandleAsync(Command(running, 1), LifecycleOperation.Pause));

        Assert.Equal(1, exception.ExpectedStateVersion);
        Assert.Equal(2, exception.ActualStateVersion);
        AssertUnchanged(running);
        AssertFailedAudit(StateVersionConflictException.ErrorCode, "RUNNING", 2);
    }

    [Fact]
    public async Task NonPositiveExpectedVersion_IsRejectedByTheDomain_WithoutAnyEffect()
    {
        var ready = Seed(Ready());

        var exception = await Assert.ThrowsAsync<InvalidInstanceException>(
            () => _handler.HandleAsync(Command(ready, 0), LifecycleOperation.Start));

        AssertUnchanged(ready);
        AssertFailedAudit(exception.Code, "READY", 1);
    }

    [Fact]
    public async Task MissingInstance_IsNotFound()
    {
        var command = new LifecycleCommand(_projectId, Guid.NewGuid(), 1);

        await Assert.ThrowsAsync<SimulatorInstanceNotFoundException>(
            () => _handler.HandleAsync(command, LifecycleOperation.Start));

        Assert.Equal(0, _store.UpdateCalls);
        Assert.Empty(_runtime.Applied);
        AssertFailedAudit(SimulatorInstanceNotFoundException.ErrorCode, null, null);
    }

    [Fact]
    public async Task InstanceOfAnotherProject_IsNotFound_AndStaysUnchanged()
    {
        var foreign = Seed(SimulatorInstance.CreateReady(
            Guid.NewGuid(), Guid.NewGuid(), "tank-model", "tank-01", Parameters()));
        var command = new LifecycleCommand(_projectId, foreign.Id, 1);

        await Assert.ThrowsAsync<SimulatorInstanceNotFoundException>(
            () => _handler.HandleAsync(command, LifecycleOperation.Start));

        Assert.Same(foreign, _store.Stored(foreign.Id));
        Assert.Empty(_runtime.Applied);
    }

    [Fact]
    public async Task RuntimeUnavailable_RestoresPreviousState_AndReportsDependencyFailure()
    {
        var ready = Seed(Ready());
        _runtime.ApplyFailure = new DependencyUnavailableException();

        await Assert.ThrowsAsync<DependencyUnavailableException>(
            () => _handler.HandleAsync(Command(ready, 1), LifecycleOperation.Start));

        var stored = _store.Stored(ready.Id)!;
        Assert.Equal(InstanceState.Ready, stored.State);
        Assert.Equal(1, stored.StateVersion);
        AssertFailedAudit(DependencyUnavailableException.ErrorCode, "READY", 1);
    }

    [Fact]
    public async Task UnexpectedRuntimeFailure_RestoresPreviousState_WithoutLeakingDetails()
    {
        var ready = Seed(Ready());
        var failure = new InvalidOperationException("model crashed at C:\\internal\\path");
        _runtime.ApplyFailure = failure;

        var thrown = await Assert.ThrowsAsync<InvalidOperationException>(
            () => _handler.HandleAsync(Command(ready, 1), LifecycleOperation.Start));

        Assert.Same(failure, thrown);
        Assert.Equal(1, _store.Stored(ready.Id)!.StateVersion);
        var audit = AssertFailedAudit("INTERNAL_ERROR", "READY", 1);
        Assert.DoesNotContain("crashed", audit.Reason, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("C:\\", audit.Reason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task RuntimeUnavailable_AndRestoreRejected_AuditNamesTheStateThatRemainedStored()
    {
        var ready = Seed(Ready());
        _runtime.ApplyFailure = new DependencyUnavailableException();
        _store.FailingUpdateCall = 2; // 1 = the change itself, 2 = the restore

        await Assert.ThrowsAsync<DependencyUnavailableException>(
            () => _handler.HandleAsync(Command(ready, 1), LifecycleOperation.Start));

        var stored = _store.Stored(ready.Id)!;
        Assert.Equal(InstanceState.Running, stored.State);
        Assert.Equal(2, stored.StateVersion);

        var audit = Assert.Single(_audit.Events);
        Assert.Equal(LifecycleAuditOutcomes.Failed, audit.Outcome);
        Assert.Equal(DependencyUnavailableException.ErrorCode, audit.Reason);
        Assert.Equal("READY", audit.PreviousState);
        Assert.Equal(1, audit.PreviousStateVersion);
        Assert.Equal("RUNNING", audit.NewState);
        Assert.Equal(2, audit.NewStateVersion);
    }

    [Fact]
    public async Task RuntimeFailure_AndRestoreThrows_OriginalRuntimeErrorIsKept()
    {
        var ready = Seed(Ready());
        var runtimeFailure = new InvalidOperationException("model crashed");
        _runtime.ApplyFailure = runtimeFailure;
        _store.FailingUpdateCall = 2;
        _store.FailingUpdateException = new DependencyUnavailableException();

        var thrown = await Assert.ThrowsAsync<InvalidOperationException>(
            () => _handler.HandleAsync(Command(ready, 1), LifecycleOperation.Start));

        Assert.Same(runtimeFailure, thrown);
        var audit = Assert.Single(_audit.Events);
        Assert.Equal("INTERNAL_ERROR", audit.Reason);
        Assert.Equal("RUNNING", audit.NewState);
        Assert.Equal(2, audit.NewStateVersion);
    }

    [Fact]
    public async Task WriterBetweenReadAndConditionalUpdate_IsAVersionConflict_WithoutActivation()
    {
        var ready = Seed(Ready());
        var concurrent = ready.Start(1).Pause(2);
        _store.BeforeUpdate = instances => instances[ready.Id] = concurrent;

        var exception = await Assert.ThrowsAsync<StateVersionConflictException>(
            () => _handler.HandleAsync(Command(ready, 1), LifecycleOperation.Start));

        Assert.Equal(1, exception.ExpectedStateVersion);
        Assert.Equal(3, exception.ActualStateVersion);
        Assert.Same(concurrent, _store.Stored(ready.Id));
        Assert.Empty(_runtime.Applied);
        AssertFailedAudit(StateVersionConflictException.ErrorCode, "READY", 1);
    }

    [Fact]
    public async Task TwoParallelStartsWithTheSameVersion_OnlyOneSucceeds()
    {
        var ready = Seed(Ready());

        var attempts = await Task.WhenAll(
            Attempt(() => _handler.HandleAsync(Command(ready, 1), LifecycleOperation.Start)),
            Attempt(() => _handler.HandleAsync(Command(ready, 1), LifecycleOperation.Start)));

        Assert.Single(attempts, a => a.Result is not null);
        Assert.Single(attempts, a => a.Error is StateVersionConflictException);

        var stored = _store.Stored(ready.Id)!;
        Assert.Equal(InstanceState.Running, stored.State);
        Assert.Equal(2, stored.StateVersion);
        Assert.Single(_runtime.Applied);
    }

    [Fact]
    public async Task OperationOnOneInstance_DoesNotChangeAnother()
    {
        var first = Seed(Ready("tank-01"));
        var second = Seed(Ready("tank-02"));

        await _handler.HandleAsync(Command(first, 1), LifecycleOperation.Start);

        Assert.Same(second, _store.Stored(second.Id));
        Assert.DoesNotContain(_runtime.Applied, a => a.InstanceId == second.Id);
    }

    [Fact]
    public async Task CancelledRequest_BeforeStart_HasNoEffect()
    {
        var ready = Seed(Ready());
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => _handler.HandleAsync(Command(ready, 1), LifecycleOperation.Start, cancellation.Token));

        AssertUnchanged(ready);
        Assert.Empty(_audit.Events);
    }

    private SimulatorInstance Seed(SimulatorInstance instance)
    {
        _store.Seed(instance);
        return instance;
    }

    private SimulatorInstance Ready(string name = "tank-01") =>
        SimulatorInstance.CreateReady(Guid.NewGuid(), _projectId, "tank-model", name, Parameters());

    private static Dictionary<string, double> Parameters() =>
        new() { ["capacityM3"] = 10, ["initialM3"] = 4 };

    private static LifecycleCommand Command(SimulatorInstance instance, int expectedStateVersion) =>
        new(instance.ProjectId, instance.Id, expectedStateVersion);

    private void AssertUnchanged(SimulatorInstance expected)
    {
        Assert.Same(expected, _store.Stored(expected.Id));
        Assert.Equal(0, _store.UpdateCalls);
        Assert.Empty(_runtime.Applied);
    }

    private LifecycleAuditEvent AssertFailedAudit(string reason, string? previousState, int? previousVersion)
    {
        var audit = Assert.Single(_audit.Events);
        Assert.Equal(UserId, audit.ActorId);
        Assert.Equal(LifecycleAuditOutcomes.Failed, audit.Outcome);
        Assert.Equal(reason, audit.Reason);
        Assert.Equal(previousState, audit.PreviousState);
        Assert.Equal(previousVersion, audit.PreviousStateVersion);
        Assert.Null(audit.NewState);
        Assert.Null(audit.NewStateVersion);
        return audit;
    }

    private static async Task<(LifecycleResult? Result, Exception? Error)> Attempt(
        Func<Task<LifecycleResult>> operation)
    {
        try
        {
            return (await operation(), null);
        }
        catch (Exception exception)
        {
            return (null, exception);
        }
    }
}

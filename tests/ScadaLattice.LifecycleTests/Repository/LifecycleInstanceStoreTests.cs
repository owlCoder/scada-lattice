using ScadaLattice.Application.Exceptions;
using ScadaLattice.Application.Simulators;
using ScadaLattice.Application.Simulators.Lifecycle;
using ScadaLattice.Domain.Simulators;
using ScadaLattice.Infrastructure.SimulatorRegistry;
using ScadaLattice.LifecycleTests.Application;

namespace ScadaLattice.LifecycleTests.Repository;

/// <summary>
/// The lifecycle store over the shared in-memory instance store, alone and together with the real
/// lifecycle handler. Authorization, audit and the runtime are test doubles here.
/// </summary>
public sealed class LifecycleInstanceStoreTests
{
    private static readonly Guid ProjectA = Guid.Parse("a0000000-0000-0000-0000-000000000001");
    private static readonly Guid ProjectB = Guid.Parse("b0000000-0000-0000-0000-000000000002");

    private static readonly IReadOnlyDictionary<string, double> TankParameters = new Dictionary<string, double>
    {
        ["capacityM3"] = 10,
        ["initialM3"] = 4,
        ["inflowM3PerS"] = 0.1,
        ["outflowM3PerS"] = 0.05
    };

    // One store object behind both ports, as instance registration and lifecycle operations share it.
    private readonly InMemorySimulatorInstanceRepository _repository = new();
    private readonly LifecycleInstanceStore _store;
    private readonly RuntimeFake _runtime = new();
    private readonly LifecycleHandler _handler;

    public LifecycleInstanceStoreTests()
    {
        _store = new LifecycleInstanceStore(_repository, _repository);
        _handler = new LifecycleHandler(
            new CurrentUserStub("operator-1"),
            new CorrelationStub(),
            new AuthorizationStub(),
            new AuditStub(),
            _store,
            _runtime,
            new FixedTimeProvider());
    }

    [Fact]
    public async Task Get_ReturnsTheInstanceOnlyInItsOwnProject()
    {
        var ready = await RegisterAsync("tank-01");

        Assert.Same(ready, await _store.GetAsync(ProjectA, ready.Id));
        Assert.Null(await _store.GetAsync(ProjectB, ready.Id));
        Assert.Null(await _store.GetAsync(ProjectA, Guid.NewGuid()));
    }

    [Fact]
    public async Task TryUpdate_WritesOnlyWithTheExpectedVersion()
    {
        var ready = await RegisterAsync("tank-01");

        Assert.True(await _store.TryUpdateAsync(ready.Start(1), 1));
        Assert.False(await _store.TryUpdateAsync(ready.Start(1), 1));

        var stored = await _repository.GetAsync(ProjectA, ready.Id);
        Assert.NotNull(stored);
        Assert.Equal(InstanceState.Running, stored.State);
        Assert.Equal(2, stored.StateVersion);
    }

    [Fact]
    public async Task Handler_Start_StoresRunningInTheSharedStore()
    {
        var ready = await RegisterAsync("tank-01");

        var result = await _handler.HandleAsync(Command(ready.Id, 1), LifecycleOperation.Start);

        Assert.Equal(InstanceState.Running, result.State);
        Assert.Equal(2, result.StateVersion);
        await AssertStoredAsync(ready.Id, InstanceState.Running, 2);
        Assert.Equal(new[] { (ready.Id, LifecycleOperation.Start) }, _runtime.Applied);
    }

    [Fact]
    public async Task Handler_FullCycle_StoresEveryStepAndResetReturnsTimeToZero()
    {
        var ready = await RegisterAsync("tank-01");

        await _handler.HandleAsync(Command(ready.Id, 1), LifecycleOperation.Start);
        await _handler.HandleAsync(Command(ready.Id, 2), LifecycleOperation.Pause);
        await AssertStoredAsync(ready.Id, InstanceState.Paused, 3);
        await _handler.HandleAsync(Command(ready.Id, 3), LifecycleOperation.Resume);
        await _handler.HandleAsync(Command(ready.Id, 4), LifecycleOperation.Stop);
        await AssertStoredAsync(ready.Id, InstanceState.Stopped, 5);
        var reset = await _handler.HandleAsync(Command(ready.Id, 5), LifecycleOperation.Reset);

        Assert.Equal(InstanceState.Ready, reset.State);
        Assert.Equal(6, reset.StateVersion);
        Assert.Equal(TimeSpan.Zero, reset.SimulatedAt);
        await AssertStoredAsync(ready.Id, InstanceState.Ready, 6);
    }

    [Fact]
    public async Task Handler_TwoConcurrentStarts_OneSucceedsAndTheOtherGetsAVersionConflict()
    {
        var ready = await RegisterAsync("tank-01");

        var outcomes = await Task.WhenAll(
            AttemptAsync(Command(ready.Id, 1), LifecycleOperation.Start),
            AttemptAsync(Command(ready.Id, 1), LifecycleOperation.Start));

        Assert.Single(outcomes, outcome => outcome is null);
        Assert.Single(outcomes, outcome => outcome is StateVersionConflictException);
        await AssertStoredAsync(ready.Id, InstanceState.Running, 2);
        Assert.Single(_runtime.Applied);
    }

    [Fact]
    public async Task Handler_StaleVersion_IsRejectedAndChangesNothing()
    {
        var ready = await RegisterAsync("tank-01");

        var error = await AttemptAsync(Command(ready.Id, 7), LifecycleOperation.Start);

        Assert.IsType<StateVersionConflictException>(error);
        await AssertStoredAsync(ready.Id, InstanceState.Ready, 1);
        Assert.Empty(_runtime.Applied);
    }

    [Fact]
    public async Task Handler_InstanceOfAnotherProject_IsNotFoundAndChangesNothing()
    {
        var ready = await RegisterAsync("tank-01");

        var error = await AttemptAsync(new LifecycleCommand(ProjectB, ready.Id, 1), LifecycleOperation.Start);

        Assert.IsType<SimulatorInstanceNotFoundException>(error);
        await AssertStoredAsync(ready.Id, InstanceState.Ready, 1);
    }

    [Fact]
    public async Task Handler_RuntimeFailure_PutsThePreviousSnapshotBack()
    {
        var ready = await RegisterAsync("tank-01");
        _runtime.ApplyFailure = new DependencyUnavailableException();

        var error = await AttemptAsync(Command(ready.Id, 1), LifecycleOperation.Start);

        Assert.IsType<DependencyUnavailableException>(error);
        await AssertStoredAsync(ready.Id, InstanceState.Ready, 1);
    }

    [Fact]
    public void Constructor_RequiresBothStorePorts()
    {
        Assert.Throws<ArgumentNullException>(() => new LifecycleInstanceStore(null!, _repository));
        Assert.Throws<ArgumentNullException>(() => new LifecycleInstanceStore(_repository, null!));
    }

    private static LifecycleCommand Command(Guid instanceId, int expectedStateVersion) =>
        new(ProjectA, instanceId, expectedStateVersion);

    private async Task<Exception?> AttemptAsync(LifecycleCommand command, LifecycleOperation operation)
    {
        try
        {
            await _handler.HandleAsync(command, operation);
            return null;
        }
        catch (Exception exception)
        {
            return exception;
        }
    }

    private async Task<SimulatorInstance> RegisterAsync(string name)
    {
        var instance = SimulatorInstance.CreateReady(Guid.NewGuid(), ProjectA, "tank-model", name, TankParameters);
        await _repository.AddAsync(instance);
        return instance;
    }

    private async Task AssertStoredAsync(Guid instanceId, InstanceState state, int stateVersion)
    {
        var stored = await _repository.GetAsync(ProjectA, instanceId);
        Assert.NotNull(stored);
        Assert.Equal(state, stored.State);
        Assert.Equal(stateVersion, stored.StateVersion);
    }
}
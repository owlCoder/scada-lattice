using ScadaLattice.Domain.Simulators;
using ScadaLattice.Infrastructure.SimulatorRegistry;

namespace ScadaLattice.LifecycleTests.Repository;

/// <summary>
/// Conditional state update of the in-memory instance store (SC-03): a snapshot is stored only when the stored
/// state version is the expected one, so concurrent writers cannot overwrite each other.
/// </summary>
public sealed class InMemoryInstanceStateWriterTests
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

    private readonly InMemorySimulatorInstanceRepository _repository = new();

    [Fact]
    public async Task TryUpdate_WithExpectedVersion_StoresTheNewSnapshot()
    {
        var ready = await RegisterAsync(ProjectA, "tank-01");

        var updated = await _repository.TryUpdateAsync(ready.Start(1), expectedStateVersion: 1);

        Assert.True(updated);
        var stored = await _repository.GetAsync(ProjectA, ready.Id);
        Assert.NotNull(stored);
        Assert.Equal(InstanceState.Running, stored.State);
        Assert.Equal(2, stored.StateVersion);
    }

    [Fact]
    public async Task TryUpdate_WithStaleVersion_ReturnsFalseAndKeepsTheStoredInstance()
    {
        var ready = await RegisterAsync(ProjectA, "tank-01");

        var updated = await _repository.TryUpdateAsync(ready.Start(1), expectedStateVersion: 5);

        Assert.False(updated);
        await AssertStoredAsync(ProjectA, ready.Id, InstanceState.Ready, 1);
    }

    [Fact]
    public async Task TryUpdate_TwoWritersWithTheSameVersion_OnlyTheFirstSucceeds()
    {
        var ready = await RegisterAsync(ProjectA, "tank-01");
        var first = ready.Start(1);
        var second = ready.Start(1);

        Assert.True(await _repository.TryUpdateAsync(first, 1));
        Assert.False(await _repository.TryUpdateAsync(second, 1));
        await AssertStoredAsync(ProjectA, ready.Id, InstanceState.Running, 2);
    }

    [Fact]
    public async Task TryUpdate_ManyParallelWritersWithTheSameVersion_ExactlyOneSucceeds()
    {
        var ready = await RegisterAsync(ProjectA, "tank-01");

        var results = await Task.WhenAll(Enumerable.Range(0, 32)
            .Select(_ => Task.Run(() => _repository.TryUpdateAsync(ready.Start(1), 1))));

        Assert.Single(results, result => result);
        await AssertStoredAsync(ProjectA, ready.Id, InstanceState.Running, 2);
    }

    [Fact]
    public async Task TryUpdate_InstanceOfAnotherProject_ReturnsFalseAndChangesNothing()
    {
        var ready = await RegisterAsync(ProjectA, "tank-01");
        var sameIdOtherProject = SimulatorInstance
            .CreateReady(ready.Id, ProjectB, ready.DefinitionId, ready.Name, TankParameters)
            .Start(1);

        var updated = await _repository.TryUpdateAsync(sameIdOtherProject, 1);

        Assert.False(updated);
        await AssertStoredAsync(ProjectA, ready.Id, InstanceState.Ready, 1);
        Assert.Null(await _repository.GetAsync(ProjectB, ready.Id));
    }

    [Fact]
    public async Task TryUpdate_UnknownInstance_ReturnsFalseAndAddsNothing()
    {
        var neverRegistered = SimulatorInstance
            .CreateReady(Guid.NewGuid(), ProjectA, "tank-model", "tank-01", TankParameters)
            .Start(1);

        var updated = await _repository.TryUpdateAsync(neverRegistered, 1);

        Assert.False(updated);
        Assert.Empty(await _repository.ListAsync(ProjectA));
    }

    [Fact]
    public async Task TryUpdate_SimulationStepWithTheSameVersion_StoresTheNewTime()
    {
        var running = await RegisterRunningAsync(ProjectA, "tank-01");
        var advanced = running.AdvanceTime(TimeSpan.FromSeconds(1));

        var updated = await _repository.TryUpdateAsync(advanced, running.StateVersion);

        Assert.True(updated);
        var stored = await _repository.GetAsync(ProjectA, running.Id);
        Assert.NotNull(stored);
        Assert.Equal(TimeSpan.FromSeconds(1), stored.SimulatedAt);
        Assert.Equal(running.StateVersion, stored.StateVersion);
    }

    [Fact]
    public async Task TryUpdate_RestoringThePreviousSnapshot_StoresTheLowerVersion()
    {
        var ready = await RegisterAsync(ProjectA, "tank-01");
        var running = ready.Start(1);
        Assert.True(await _repository.TryUpdateAsync(running, 1));

        // The lifecycle handler puts the previous snapshot back when the runtime could not apply a change.
        var restored = await _repository.TryUpdateAsync(ready, running.StateVersion);

        Assert.True(restored);
        await AssertStoredAsync(ProjectA, ready.Id, InstanceState.Ready, 1);
    }

    [Fact]
    public async Task TryUpdate_SnapshotWithAnotherName_ThrowsAndKeepsTheStoredInstance()
    {
        var ready = await RegisterAsync(ProjectA, "tank-01");
        var renamed = SimulatorInstance.CreateReady(ready.Id, ProjectA, ready.DefinitionId, "tank-99", TankParameters);

        await Assert.ThrowsAsync<InvalidOperationException>(() => _repository.TryUpdateAsync(renamed, 1));
        var stored = await _repository.GetAsync(ProjectA, ready.Id);
        Assert.NotNull(stored);
        Assert.Equal("tank-01", stored.Name);
    }

    [Fact]
    public async Task TryUpdate_SnapshotWithOtherParameters_ThrowsAndKeepsTheStoredInstance()
    {
        var ready = await RegisterAsync(ProjectA, "tank-01");
        var changed = new Dictionary<string, double>(TankParameters) { ["capacityM3"] = 20 };
        var reparameterized = SimulatorInstance.CreateReady(ready.Id, ProjectA, ready.DefinitionId, ready.Name, changed);

        await Assert.ThrowsAsync<InvalidOperationException>(() => _repository.TryUpdateAsync(reparameterized, 1));
        var stored = await _repository.GetAsync(ProjectA, ready.Id);
        Assert.NotNull(stored);
        Assert.Equal(10.0, stored.Parameters["capacityM3"]);
    }

    [Fact]
    public async Task TryUpdate_OneInstance_LeavesOtherInstancesUnchanged()
    {
        var first = await RegisterAsync(ProjectA, "tank-01");
        var second = await RegisterAsync(ProjectA, "tank-02");

        Assert.True(await _repository.TryUpdateAsync(first.Start(1), 1));

        await AssertStoredAsync(ProjectA, first.Id, InstanceState.Running, 2);
        await AssertStoredAsync(ProjectA, second.Id, InstanceState.Ready, 1);
    }

    [Fact]
    public async Task TryUpdate_CancelledRequest_ThrowsAndChangesNothing()
    {
        var ready = await RegisterAsync(ProjectA, "tank-01");
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => _repository.TryUpdateAsync(ready.Start(1), 1, cancelled.Token));
        await AssertStoredAsync(ProjectA, ready.Id, InstanceState.Ready, 1);
    }

    private async Task<SimulatorInstance> RegisterAsync(Guid projectId, string name)
    {
        var instance = SimulatorInstance.CreateReady(Guid.NewGuid(), projectId, "tank-model", name, TankParameters);
        await _repository.AddAsync(instance);
        return instance;
    }

    private async Task<SimulatorInstance> RegisterRunningAsync(Guid projectId, string name)
    {
        var ready = await RegisterAsync(projectId, name);
        var running = ready.Start(1);
        Assert.True(await _repository.TryUpdateAsync(running, 1));
        return running;
    }

    private async Task AssertStoredAsync(Guid projectId, Guid instanceId, InstanceState state, int stateVersion)
    {
        var stored = await _repository.GetAsync(projectId, instanceId);
        Assert.NotNull(stored);
        Assert.Equal(state, stored.State);
        Assert.Equal(stateVersion, stored.StateVersion);
    }
}
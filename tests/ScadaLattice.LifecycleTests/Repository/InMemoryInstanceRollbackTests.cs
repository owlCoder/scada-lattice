using ScadaLattice.Domain.Simulators;
using ScadaLattice.Infrastructure.ProjectRepository.InMemory;
using ScadaLattice.Infrastructure.SimulatorRegistry;

namespace ScadaLattice.LifecycleTests.Repository;

/// <summary>
/// Rollback of a failed unit of work over the in-memory instance store while lifecycle operations and
/// simulation steps change instances outside that unit of work.
/// </summary>
public sealed class InMemoryInstanceRollbackTests
{
    private static readonly Guid ProjectA = Guid.Parse("a0000000-0000-0000-0000-000000000001");

    private static readonly IReadOnlyDictionary<string, double> TankParameters = new Dictionary<string, double>
    {
        ["capacityM3"] = 10,
        ["initialM3"] = 4,
        ["inflowM3PerS"] = 0.1,
        ["outflowM3PerS"] = 0.05
    };

    private readonly InMemorySimulatorInstanceRepository _repository = new();

    [Fact]
    public async Task FailedUnitOfWork_KeepsLifecycleChangesMadeWhileItRan()
    {
        var instance = await RegisterAsync("tank-01");

        await Assert.ThrowsAsync<InvalidOperationException>(() => UnitOfWork().ExecuteAsync(async token =>
        {
            // A start and a simulation step that happen while the unit of work is open.
            var running = instance.Start(1);
            Assert.True(await _repository.TryUpdateAsync(running, 1, token));
            Assert.True(await _repository.TryUpdateAsync(running.AdvanceTime(TimeSpan.FromSeconds(1)), 2, token));

            await _repository.AddAsync(Ready("tank-02"), token);
            throw new InvalidOperationException("Failure after the writes.");
        }));

        var stored = await _repository.GetAsync(ProjectA, instance.Id);
        Assert.NotNull(stored);
        Assert.Equal(InstanceState.Running, stored.State);
        Assert.Equal(2, stored.StateVersion);
        Assert.Equal(TimeSpan.FromSeconds(1), stored.SimulatedAt);

        var listed = Assert.Single(await _repository.ListAsync(ProjectA));
        Assert.Equal(instance.Id, listed.Id);
    }

    [Fact]
    public async Task FailedUnitOfWork_BringsBackARemovedInstance()
    {
        var instance = await RegisterAsync("tank-01");
        Assert.True(await _repository.TryUpdateAsync(instance.Start(1), 1));

        await Assert.ThrowsAsync<InvalidOperationException>(() => UnitOfWork().ExecuteAsync(async token =>
        {
            Assert.True(await _repository.RemoveAsync(ProjectA, instance.Id, token));
            throw new InvalidOperationException("Failure after the removal.");
        }));

        var stored = await _repository.GetAsync(ProjectA, instance.Id);
        Assert.NotNull(stored);
        Assert.Equal(InstanceState.Running, stored.State);
        Assert.Equal(2, stored.StateVersion);
    }

    [Fact]
    public async Task FailedUnitOfWork_RemovesAnInstanceAddedDuringIt()
    {
        var added = Ready("tank-01");

        await Assert.ThrowsAsync<InvalidOperationException>(() => UnitOfWork().ExecuteAsync(async token =>
        {
            await _repository.AddAsync(added, token);
            throw new InvalidOperationException("Failure after the registration.");
        }));

        Assert.Null(await _repository.GetAsync(ProjectA, added.Id));
    }

    [Fact]
    public async Task Restore_UsesTheSnapshotWhenTheRegistrationWasReplaced()
    {
        var instance = await RegisterAsync("tank-01");
        var snapshot = _repository.Capture();

        Assert.True(await _repository.RemoveAsync(ProjectA, instance.Id));
        await _repository.AddAsync(SimulatorInstance.CreateReady(
            instance.Id, ProjectA, "tank-model", "tank-renamed", TankParameters));

        _repository.Restore(snapshot);

        var stored = await _repository.GetAsync(ProjectA, instance.Id);
        Assert.NotNull(stored);
        Assert.Equal("tank-01", stored.Name);
    }

    [Fact]
    public void Restore_RejectsASnapshotOfAnotherStore()
    {
        Assert.Throws<ArgumentException>(() => _repository.Restore(new object()));
    }

    private InMemoryUnitOfWork UnitOfWork() =>
        new(new InMemoryProjectStore(), new IInMemoryTransactionParticipant[] { _repository });

    private async Task<SimulatorInstance> RegisterAsync(string name)
    {
        var instance = Ready(name);
        await _repository.AddAsync(instance);
        return instance;
    }

    private static SimulatorInstance Ready(string name) =>
        SimulatorInstance.CreateReady(Guid.NewGuid(), ProjectA, "tank-model", name, TankParameters);
}
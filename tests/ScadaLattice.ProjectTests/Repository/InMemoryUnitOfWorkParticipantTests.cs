using Microsoft.Extensions.DependencyInjection;
using ScadaLattice.Domain.Project;
using ScadaLattice.Infrastructure.ProjectRepository;
using ScadaLattice.Infrastructure.ProjectRepository.InMemory;
using ScadaLattice.ProjectTests.Support;

namespace ScadaLattice.ProjectTests.Repository;

public sealed class InMemoryUnitOfWorkParticipantTests
{
    [Fact]
    public async Task A_failed_unit_of_work_restores_participants_and_projects()
    {
        var store = new InMemoryProjectStore();
        var repository = new InMemoryProjectRepository(store);
        var participant = new ListParticipant();
        participant.Values.Add("before");
        var unitOfWork = new InMemoryUnitOfWork(store, new IInMemoryTransactionParticipant[] { participant });

        await Assert.ThrowsAsync<InvalidOperationException>(() => unitOfWork.ExecuteAsync(async token =>
        {
            await repository.SaveAsync(ProjectExamples.Create(), ProjectConfigVersions.NotStored, token);
            participant.Values.Add("during");
            throw new InvalidOperationException("Failure after both writes.");
        }));

        Assert.Empty(await repository.ListAsync());
        Assert.Equal(new[] { "before" }, participant.Values);
    }

    [Fact]
    public async Task A_successful_unit_of_work_keeps_participant_changes()
    {
        var participant = new ListParticipant();
        var unitOfWork = new InMemoryUnitOfWork(new InMemoryProjectStore(), new IInMemoryTransactionParticipant[] { participant });

        await unitOfWork.ExecuteAsync(_ =>
        {
            participant.Values.Add("committed");
            return Task.CompletedTask;
        });

        Assert.Equal(new[] { "committed" }, participant.Values);
        Assert.Equal(0, participant.Restores);
    }

    [Fact]
    public async Task Every_participant_is_restored_when_the_work_fails()
    {
        var first = new ListParticipant();
        var second = new ListParticipant();
        var unitOfWork = new InMemoryUnitOfWork(new InMemoryProjectStore(), new IInMemoryTransactionParticipant[] { first, second });

        await Assert.ThrowsAsync<InvalidOperationException>(() => unitOfWork.ExecuteAsync(_ =>
        {
            first.Values.Add("a");
            second.Values.Add("b");
            throw new InvalidOperationException();
        }));

        Assert.Empty(first.Values);
        Assert.Empty(second.Values);
    }

    [Fact]
    public async Task Registered_participants_are_used_by_the_registered_unit_of_work()
    {
        var participant = new ListParticipant();
        var services = new ServiceCollection()
            .AddInMemoryProjectRepository()
            .AddSingleton<IInMemoryTransactionParticipant>(participant)
            .BuildServiceProvider();
        var unitOfWork = services.GetRequiredService<IUnitOfWork>();

        await Assert.ThrowsAsync<InvalidOperationException>(() => unitOfWork.ExecuteAsync(_ =>
        {
            participant.Values.Add("rolled back");
            throw new InvalidOperationException();
        }));

        Assert.Empty(participant.Values);
        Assert.Equal(1, participant.Restores);
    }

    [Fact]
    public void A_null_participant_list_is_rejected()
    {
        Assert.Throws<ArgumentNullException>(() => new InMemoryUnitOfWork(new InMemoryProjectStore(), null!));
    }

    private sealed class ListParticipant : IInMemoryTransactionParticipant
    {
        public List<string> Values { get; } = new();

        public int Restores { get; private set; }

        public object Capture() => Values.ToList();

        public void Restore(object snapshot)
        {
            Restores++;
            Values.Clear();
            Values.AddRange((List<string>)snapshot);
        }
    }
}

namespace ScadaLattice.Infrastructure.ProjectRepository.InMemory;

using ScadaLattice.Domain.Project;

public sealed class InMemoryUnitOfWork : IUnitOfWork
{
    private readonly InMemoryProjectStore _store;
    private readonly IReadOnlyList<IInMemoryTransactionParticipant> _participants;

    public InMemoryUnitOfWork(InMemoryProjectStore store)
        : this(store, Array.Empty<IInMemoryTransactionParticipant>())
    {
    }

    public InMemoryUnitOfWork(InMemoryProjectStore store, IEnumerable<IInMemoryTransactionParticipant> participants)
    {
        ArgumentNullException.ThrowIfNull(participants);
        _store = store;
        _participants = participants.ToList().AsReadOnly();
    }

    public Task ExecuteAsync(Func<CancellationToken, Task> work, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(work);
        if (_participants.Count == 0)
        {
            return _store.ExecuteInTransactionAsync(work, cancellationToken);
        }

        return _store.ExecuteInTransactionAsync(async token =>
        {
            var snapshots = _participants.Select(participant => (Participant: participant, Snapshot: participant.Capture())).ToList();
            try
            {
                await work(token).ConfigureAwait(false);
            }
            catch
            {
                foreach (var (participant, snapshot) in snapshots)
                {
                    participant.Restore(snapshot);
                }

                throw;
            }
        }, cancellationToken);
    }
}

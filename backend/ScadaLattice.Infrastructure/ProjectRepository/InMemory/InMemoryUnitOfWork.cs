namespace ScadaLattice.Infrastructure.ProjectRepository.InMemory;

using ScadaLattice.Domain.Project;

public sealed class InMemoryUnitOfWork : IUnitOfWork
{
    private readonly InMemoryProjectStore _store;

    public InMemoryUnitOfWork(InMemoryProjectStore store)
    {
        _store = store;
    }

    public Task ExecuteAsync(Func<CancellationToken, Task> work, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(work);
        return _store.ExecuteInTransactionAsync(work, cancellationToken);
    }
}

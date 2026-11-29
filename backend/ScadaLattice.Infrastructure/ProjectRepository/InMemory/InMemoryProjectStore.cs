namespace ScadaLattice.Infrastructure.ProjectRepository.InMemory;

using ScadaLattice.Domain.Project;

/// <summary>
/// Process-local project store. Copies are returned so callers cannot change stored state except through Save.
/// A unit of work holds the store until it commits or restores the previous snapshot.
/// </summary>
public sealed class InMemoryProjectStore
{
    private readonly SemaphoreSlim _mutex = new(1, 1);
    private readonly AsyncLocal<int> _transactionDepth = new();
    private Dictionary<Guid, ScadaProject> _projects = new();

    private bool InTransaction => _transactionDepth.Value > 0;

    public async Task<T> ReadAsync<T>(
        Func<IReadOnlyDictionary<Guid, ScadaProject>, T> read,
        CancellationToken cancellationToken)
    {
        if (InTransaction)
        {
            return read(_projects);
        }

        await _mutex.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return read(_projects);
        }
        finally
        {
            _mutex.Release();
        }
    }

    public async Task MutateAsync(Action<Dictionary<Guid, ScadaProject>> mutate, CancellationToken cancellationToken)
    {
        if (InTransaction)
        {
            mutate(_projects);
            return;
        }

        await _mutex.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            mutate(_projects);
        }
        finally
        {
            _mutex.Release();
        }
    }

    public async Task ExecuteInTransactionAsync(Func<CancellationToken, Task> work, CancellationToken cancellationToken)
    {
        if (InTransaction)
        {
            throw new InvalidOperationException("Unit of work cannot be nested.");
        }

        await _mutex.WaitAsync(cancellationToken).ConfigureAwait(false);
        var snapshot = _projects.ToDictionary(pair => pair.Key, pair => pair.Value.Copy());
        _transactionDepth.Value = 1;
        try
        {
            await work(cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            _projects = snapshot;
            throw;
        }
        finally
        {
            _transactionDepth.Value = 0;
            _mutex.Release();
        }
    }
}

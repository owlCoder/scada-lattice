using ScadaLattice.Domain.Audit;

namespace ScadaLattice.AuditTests.Repository;

/// <summary>
/// Base for the repository tests. Each storage implementation (memory, PostgreSQL) supplies its own repository
/// and runs the same tests, so one can replace the other.
/// </summary>
public abstract class AuditEventRepositoryContract : IAsyncLifetime
{
    private IAuditEventRepository _repository = null!;

    protected IAuditEventRepository Repository => _repository;

    public async Task InitializeAsync() => _repository = await CreateAsync();

    public Task DisposeAsync() => DisposeCreatedAsync();

    protected abstract Task<IAuditEventRepository> CreateAsync();

    protected virtual Task DisposeCreatedAsync() => Task.CompletedTask;
}

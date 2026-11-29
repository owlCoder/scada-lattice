using ScadaLattice.Domain.Project;

namespace ScadaLattice.ProjectTests.Repository;

public sealed record RepositorySet(
    IProjectRepository Primary,
    IProjectRepository Secondary,
    IUnitOfWork UnitOfWork,
    IProjectLookup Lookup);

public abstract class ProjectRepositoryContract : IAsyncLifetime
{
    private RepositorySet _set = null!;

    protected IProjectRepository Repository => _set.Primary;

    protected IProjectRepository SecondRepository => _set.Secondary;

    protected IUnitOfWork UnitOfWork => _set.UnitOfWork;

    protected IProjectLookup Lookup => _set.Lookup;

    public async Task InitializeAsync() => _set = await CreateAsync();

    public Task DisposeAsync() => DisposeCreatedAsync();

    protected abstract Task<RepositorySet> CreateAsync();

    protected virtual Task DisposeCreatedAsync() => Task.CompletedTask;
}

using ScadaLattice.Infrastructure.ProjectRepository;
using ScadaLattice.Infrastructure.ProjectRepository.InMemory;

namespace ScadaLattice.ProjectTests.Repository;

public sealed class InMemoryProjectRepositoryTests : ProjectRepositoryContractTests
{
    private readonly InMemoryProjectStore _store = new();

    protected override Task<RepositorySet> CreateAsync()
    {
        var primary = new InMemoryProjectRepository(_store);
        return Task.FromResult(new RepositorySet(
            primary,
            new InMemoryProjectRepository(_store),
            new InMemoryUnitOfWork(_store),
            new ProjectLookup(primary)));
    }
}

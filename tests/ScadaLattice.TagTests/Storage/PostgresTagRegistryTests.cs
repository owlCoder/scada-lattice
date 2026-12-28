using ScadaLattice.Infrastructure.ProjectRepository.Postgres;
using ScadaLattice.Infrastructure.TagRegistry.Postgres;
using ScadaLattice.TagTests.Registry;

namespace ScadaLattice.TagTests.Storage;

/// <summary>The same contract as the in-memory registry (ARH-05), over PostgreSQL.</summary>
public sealed class PostgresTagRegistryTests : TagRegistryContractTests, IClassFixture<PostgresTagDatabase>
{
    private readonly PostgresTagDatabase _database;
    private readonly ProjectDbContext _primary;
    private readonly ProjectDbContext _secondary;

    public PostgresTagRegistryTests(PostgresTagDatabase database)
    {
        _database = database;
        _primary = database.CreateProjectContext();
        _secondary = database.CreateProjectContext();
    }

    protected override async Task<TagRegistrySet> CreateAsync()
    {
        await _database.ClearAsync();
        return new TagRegistrySet(
            new PostgresTagRegistry(new ProjectDbTransactionAccessor(_primary)),
            new PostgresTagRegistry(new ProjectDbTransactionAccessor(_secondary)));
    }

    protected override async Task DisposeCreatedAsync()
    {
        await _primary.DisposeAsync();
        await _secondary.DisposeAsync();
    }
}

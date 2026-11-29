using Microsoft.EntityFrameworkCore;
using ScadaLattice.Infrastructure.ProjectRepository;
using ScadaLattice.Infrastructure.ProjectRepository.Postgres;
using Testcontainers.PostgreSql;

namespace ScadaLattice.ProjectTests.Repository;

public sealed class PostgresDatabase : IAsyncLifetime
{
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder()
        .WithImage("postgres:16-alpine")
        .WithDatabase("scadalattice")
        .WithUsername("scadalattice")
        .WithPassword("test_only")
        .Build();

    public async Task InitializeAsync()
    {
        await _container.StartAsync();
        await using var context = CreateContext();
        await context.Database.MigrateAsync();
    }

    public async Task DisposeAsync() => await _container.DisposeAsync();

    public ProjectDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<ProjectDbContext>()
            .UseNpgsql(_container.GetConnectionString())
            .Options;
        return new ProjectDbContext(options);
    }
}

public sealed class PostgresProjectRepositoryTests : ProjectRepositoryContractTests, IClassFixture<PostgresDatabase>
{
    private readonly PostgresDatabase _database;
    private ProjectDbContext? _primary;
    private ProjectDbContext? _secondary;

    public PostgresProjectRepositoryTests(PostgresDatabase database)
    {
        _database = database;
    }

    protected override async Task<RepositorySet> CreateAsync()
    {
        _primary = _database.CreateContext();
        _secondary = _database.CreateContext();
        await _primary.Database.ExecuteSqlRawAsync("TRUNCATE TABLE project_config_versions, projects CASCADE");

        var primary = new PostgresProjectRepository(_primary);
        return new RepositorySet(
            primary,
            new PostgresProjectRepository(_secondary),
            new PostgresUnitOfWork(_primary),
            new ProjectLookup(primary));
    }

    protected override async Task DisposeCreatedAsync()
    {
        if (_primary is not null)
        {
            await _primary.DisposeAsync();
        }

        if (_secondary is not null)
        {
            await _secondary.DisposeAsync();
        }
    }
}

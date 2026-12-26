using Microsoft.EntityFrameworkCore;
using ScadaLattice.Domain.Audit;
using ScadaLattice.Infrastructure.AuditRepository.Postgres;
using Testcontainers.PostgreSql;

namespace ScadaLattice.AuditTests.Repository;

/// <summary>One throw-away PostgreSQL container for all tests in this class. Needs Docker running.</summary>
public sealed class PostgresAuditDatabase : IAsyncLifetime, IDbContextFactory<AuditDbContext>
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
        await using var context = CreateDbContext();
        await context.Database.MigrateAsync();
    }

    public async Task DisposeAsync() => await _container.DisposeAsync();

    public AuditDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<AuditDbContext>()
            .UseNpgsql(
                _container.GetConnectionString(),
                npgsql => npgsql.MigrationsHistoryTable(AuditDbContext.MigrationsHistoryTable))
            .Options;
        return new AuditDbContext(options);
    }
}

public sealed class PostgresAuditEventRepositoryTests : AuditEventRepositoryContractTests, IClassFixture<PostgresAuditDatabase>
{
    private readonly PostgresAuditDatabase _database;

    public PostgresAuditEventRepositoryTests(PostgresAuditDatabase database)
    {
        _database = database;
    }

    protected override async Task<IAuditEventRepository> CreateAsync()
    {
        await using (var context = _database.CreateDbContext())
        {
            await context.Database.ExecuteSqlRawAsync("TRUNCATE TABLE audit");
        }

        return new PostgresAuditEventRepository(_database);
    }
}

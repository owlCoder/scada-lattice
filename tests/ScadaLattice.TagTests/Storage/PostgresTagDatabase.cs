using Microsoft.EntityFrameworkCore;
using Npgsql;
using ScadaLattice.Infrastructure.ProjectRepository.Postgres;
using ScadaLattice.Infrastructure.TagRegistry.Postgres;
using Testcontainers.PostgreSql;

namespace ScadaLattice.TagTests.Storage;

/// <summary>One throw-away PostgreSQL container for all tests in one class. Needs Docker running.</summary>
public sealed class PostgresTagDatabase : IAsyncLifetime, IDbContextFactory<TagDbContext>
{
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder()
        .WithImage("postgres:16-alpine")
        .WithDatabase("scadalattice")
        .WithUsername("scadalattice")
        .WithPassword("test_only")
        .Build();

    /// <summary>The pool is smaller than the server limit, so a test with many parallel calls waits instead of failing.</summary>
    private string ConnectionString =>
        new NpgsqlConnectionStringBuilder(_container.GetConnectionString()) { MaxPoolSize = 20 }.ConnectionString;

    public async Task InitializeAsync()
    {
        await _container.StartAsync();
        await using var project = CreateProjectContext();
        await project.Database.MigrateAsync();
        await using var tags = TagDbContext.On(project.Database.GetDbConnection());
        await tags.Database.MigrateAsync();
    }

    public async Task DisposeAsync() => await _container.DisposeAsync();

    /// <summary>A project context with its own connection, as every request scope has.</summary>
    public ProjectDbContext CreateProjectContext() =>
        new(new DbContextOptionsBuilder<ProjectDbContext>().UseNpgsql(ConnectionString).Options);

    /// <summary>A tag context with its own connection, as the current value store uses.</summary>
    public TagDbContext CreateDbContext() =>
        new(new DbContextOptionsBuilder<TagDbContext>().UseNpgsql(ConnectionString).Options);

    public async Task ClearAsync()
    {
        await using var project = CreateProjectContext();
        await project.Database.ExecuteSqlRawAsync("TRUNCATE TABLE tags, projects CASCADE");
    }
}

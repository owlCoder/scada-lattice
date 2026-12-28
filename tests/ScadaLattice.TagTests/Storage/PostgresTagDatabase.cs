using Microsoft.EntityFrameworkCore;
using ScadaLattice.Infrastructure.ProjectRepository.Postgres;
using ScadaLattice.Infrastructure.TagRegistry.Postgres;
using Testcontainers.PostgreSql;

namespace ScadaLattice.TagTests.Storage;

/// <summary>One throw-away PostgreSQL container for all tests in one class. Needs Docker running.</summary>
public sealed class PostgresTagDatabase : IAsyncLifetime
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
        await using var project = CreateProjectContext();
        await project.Database.MigrateAsync();
        await using var tags = TagDbContext.On(project.Database.GetDbConnection());
        await tags.Database.MigrateAsync();
    }

    public async Task DisposeAsync() => await _container.DisposeAsync();

    /// <summary>A project context with its own connection, as every request scope has.</summary>
    public ProjectDbContext CreateProjectContext() =>
        new(new DbContextOptionsBuilder<ProjectDbContext>().UseNpgsql(_container.GetConnectionString()).Options);

    public async Task ClearAsync()
    {
        await using var project = CreateProjectContext();
        await project.Database.ExecuteSqlRawAsync("TRUNCATE TABLE tags, projects CASCADE");
    }
}

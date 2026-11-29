using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace ScadaLattice.Infrastructure.ProjectRepository.Postgres;

/// <summary>
/// Used by <c>dotnet ef</c>. The password falls back to the non-secret example in <c>.env.example</c>.
/// Set <c>SCADALATTICE_PROJECTS_CONNECTION</c> to apply migrations to another database.
/// </summary>
public sealed class ProjectDbContextFactory : IDesignTimeDbContextFactory<ProjectDbContext>
{
    public const string ConnectionStringVariable = "SCADALATTICE_PROJECTS_CONNECTION";

    public ProjectDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable(ConnectionStringVariable)
            ?? BuildFromPostgresEnvironment()
            ?? "Host=localhost;Port=5432;Database=scadalattice;Username=scadalattice;Password=change_me";

        var options = new DbContextOptionsBuilder<ProjectDbContext>()
            .UseNpgsql(connectionString)
            .Options;
        return new ProjectDbContext(options);
    }

    private static string? BuildFromPostgresEnvironment()
    {
        var password = Environment.GetEnvironmentVariable("POSTGRES_PASSWORD");
        if (string.IsNullOrEmpty(password))
        {
            return null;
        }

        var host = Environment.GetEnvironmentVariable("POSTGRES_HOST") ?? "localhost";
        var port = Environment.GetEnvironmentVariable("POSTGRES_PORT") ?? "5432";
        var database = Environment.GetEnvironmentVariable("POSTGRES_DB") ?? "scadalattice";
        var user = Environment.GetEnvironmentVariable("POSTGRES_USER") ?? "scadalattice";
        return $"Host={host};Port={port};Database={database};Username={user};Password={password}";
    }
}

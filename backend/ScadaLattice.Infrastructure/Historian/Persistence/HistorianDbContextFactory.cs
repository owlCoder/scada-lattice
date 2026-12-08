using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace ScadaLattice.Infrastructure.Historian.Persistence;

public sealed class HistorianDbContextFactory : IDesignTimeDbContextFactory<HistorianDbContext>
{
    public const string ConnectionStringVariable = "SCADALATTICE_HISTORIAN_CONNECTION";

    public HistorianDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable(ConnectionStringVariable)
            ?? BuildFromPostgresEnvironment()
            ?? "Host=localhost;Port=5432;Database=scadalattice;Username=scadalattice;Password=change_me";

        var options = new DbContextOptionsBuilder<HistorianDbContext>()
            .UseNpgsql(connectionString)
            .Options;

        return new HistorianDbContext(options);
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
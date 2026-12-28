using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace ScadaLattice.Infrastructure.AlarmRepository.Postgres;

/// <summary>Design-time context factory for <c>dotnet ef</c> alarm migrations.</summary>
public sealed class AlarmDbContextDesignTimeFactory : IDesignTimeDbContextFactory<AlarmDbContext>
{
    public const string ConnectionStringVariable = "SCADALATTICE_ALARMS_CONNECTION";

    public AlarmDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable(ConnectionStringVariable)
            ?? Environment.GetEnvironmentVariable("SCADALATTICE_PROJECTS_CONNECTION");

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                $"Set {ConnectionStringVariable} or SCADALATTICE_PROJECTS_CONNECTION before running alarm migrations.");
        }

        var options = new DbContextOptionsBuilder<AlarmDbContext>()
            .UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable(AlarmDbContext.MigrationsHistoryTable))
            .Options;
        return new AlarmDbContext(options);
    }
}

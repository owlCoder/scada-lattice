using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace ScadaLattice.Infrastructure.AuditRepository.Postgres;

/// <summary>
/// Used by <c>dotnet ef</c> only. Same database and defaults as the project module; set
/// <c>SCADALATTICE_AUDIT_CONNECTION</c> to point at another database.
/// </summary>
public sealed class AuditDbContextDesignTimeFactory : IDesignTimeDbContextFactory<AuditDbContext>
{
    public const string ConnectionStringVariable = "SCADALATTICE_AUDIT_CONNECTION";

    public AuditDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable(ConnectionStringVariable)
            ?? Environment.GetEnvironmentVariable("SCADALATTICE_PROJECTS_CONNECTION")
            ?? "Host=localhost;Port=5432;Database=scadalattice;Username=scadalattice;Password=change_me";

        var options = new DbContextOptionsBuilder<AuditDbContext>()
            .UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable(AuditDbContext.MigrationsHistoryTable))
            .Options;
        return new AuditDbContext(options);
    }
}

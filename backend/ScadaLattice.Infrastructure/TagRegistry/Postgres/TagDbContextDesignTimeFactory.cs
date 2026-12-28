using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace ScadaLattice.Infrastructure.TagRegistry.Postgres;

/// <summary>
/// Used by <c>dotnet ef</c> only. The tags are in the project database, so it reads the same
/// <c>SCADALATTICE_PROJECTS_CONNECTION</c> as the project module.
/// </summary>
public sealed class TagDbContextDesignTimeFactory : IDesignTimeDbContextFactory<TagDbContext>
{
    public TagDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("SCADALATTICE_PROJECTS_CONNECTION")
            ?? "Host=localhost;Port=5432;Database=scadalattice;Username=scadalattice;Password=change_me";

        return new TagDbContext(new DbContextOptionsBuilder<TagDbContext>()
            .UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable(TagDbContext.MigrationsHistoryTable))
            .Options);
    }
}

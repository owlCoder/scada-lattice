using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ScadaLattice.Domain.Audit;
using ScadaLattice.Infrastructure.AuditRepository.InMemory;
using ScadaLattice.Infrastructure.AuditRepository.Postgres;

namespace ScadaLattice.Infrastructure.AuditRepository;

public static class AuditRepositoryServiceCollectionExtensions
{
    public static IServiceCollection AddInMemoryAuditRepository(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddSingleton<IAuditEventRepository, InMemoryAuditEventRepository>();
        return services;
    }

    public static IServiceCollection AddPostgresAuditRepository(
        this IServiceCollection services,
        string connectionString)
    {
        ArgumentNullException.ThrowIfNull(services);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new ArgumentException("PostgreSQL connection string is required.", nameof(connectionString));
        }

        services.AddDbContextFactory<AuditDbContext>(options => options.UseNpgsql(
            connectionString,
            npgsql => npgsql.MigrationsHistoryTable(AuditDbContext.MigrationsHistoryTable)));
        services.AddSingleton<IAuditEventRepository, PostgresAuditEventRepository>();
        return services;
    }

    public static async Task MigrateAuditDatabaseAsync(
        this IServiceProvider services,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(services);
        var factory = services.GetRequiredService<IDbContextFactory<AuditDbContext>>();
        await using var context = await factory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await context.Database.MigrateAsync(cancellationToken).ConfigureAwait(false);
    }
}

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ScadaLattice.Domain.Alarms;
using ScadaLattice.Domain.Alarms.Interfaces;
using ScadaLattice.Infrastructure.AlarmRepository.Postgres;

namespace ScadaLattice.Infrastructure.AlarmRepository;

public static class AlarmRepositoryServiceCollectionExtensions
{
    public static IServiceCollection AddPostgresAlarmRepositories(
        this IServiceCollection services,
        string connectionString)
    {
        ArgumentNullException.ThrowIfNull(services);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new ArgumentException("PostgreSQL connection string is required.", nameof(connectionString));
        }

        services.AddDbContextFactory<AlarmDbContext>(options => options.UseNpgsql(
            connectionString,
            npgsql => npgsql.MigrationsHistoryTable(AlarmDbContext.MigrationsHistoryTable)));
        services.AddSingleton<IAlarmRuleRepository, PostgresAlarmRuleRepository>();
        services.AddSingleton<IAlarmOccurrenceRepository, PostgresAlarmOccurrenceRepository>();
        return services;
    }

    public static async Task MigrateAlarmDatabaseAsync(
        this IServiceProvider services,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(services);
        var factory = services.GetRequiredService<IDbContextFactory<AlarmDbContext>>();
        await using var context = await factory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await context.Database.MigrateAsync(cancellationToken).ConfigureAwait(false);
    }
}

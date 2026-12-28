using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ScadaLattice.Application.Tags.Quality;
using ScadaLattice.Application.Tags.Storage;
using ScadaLattice.Domain.Tags.Quality;
using ScadaLattice.Infrastructure.CurrentTagValues.Postgres;
using ScadaLattice.Infrastructure.TagRegistry.Postgres;

namespace ScadaLattice.Infrastructure.CurrentTagValues;

public static class PostgresCurrentTagValuesServiceCollectionExtensions
{
    /// <summary>
    /// Registers the PostgreSQL current values, <see cref="TagReadingRecorder"/> and the background stale check
    /// (<see cref="StaleTagMonitor"/>). The SC-07 history must be registered first: durable storage has no stand-in
    /// that would lose readings. Apply the migrations with <c>MigrateTagDatabaseAsync</c>, because the stale check
    /// reads the table from the start. Values that become STALE are recorded in the SC-09 audit, so an audit store
    /// must be registered.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="connectionString">The project database, the same as in <c>AddPostgresProjectRepository</c>.</param>
    /// <exception cref="InvalidOperationException">No <see cref="ITagReadingHistory"/> is registered yet.</exception>
    public static IServiceCollection AddPostgresCurrentTagValues(
        this IServiceCollection services,
        string connectionString)
    {
        ArgumentNullException.ThrowIfNull(services);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new ArgumentException("PostgreSQL connection string is required.", nameof(connectionString));
        }

        if (!services.Any(descriptor => descriptor.ServiceType == typeof(ITagReadingHistory)))
        {
            throw new InvalidOperationException(
                "AddPostgresCurrentTagValues needs an ITagReadingHistory. Register the SC-07 history before it.");
        }

        services.TryAddSingleton(TimeProvider.System);
        services.AddDbContextFactory<TagDbContext>(options => options.UseNpgsql(
            connectionString,
            npgsql => npgsql.MigrationsHistoryTable(TagDbContext.MigrationsHistoryTable)));
        services.AddSingleton<PostgresCurrentTagValueStore>();
        services.AddSingleton<ICurrentTagValueStore>(provider =>
            ActivatorUtilities.CreateInstance<AuditedCurrentTagValueStore>(
                provider, provider.GetRequiredService<PostgresCurrentTagValueStore>()));
        services.TryAddSingleton<StepSequenceTracker>();
        services.TryAddScoped<TagReadingRecorder>();
        services.AddStaleTagMonitor();
        return services;
    }
}

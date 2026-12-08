using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ScadaLattice.Application.Historian;
using ScadaLattice.Application.Historian.Interfaces;
using ScadaLattice.Infrastructure.Historian.Persistence;
using ScadaLattice.Infrastructure.Historian.Repositories;
using ScadaLattice.Infrastructure.Historian.Repositories.InMemoryRepository;

namespace ScadaLattice.Infrastructure.Historian;

public static class HistorianServiceCollectionExtensions
{
    public static IServiceCollection AddInMemoryHistorianRepository(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddSingleton<ITagReadingRepository, InMemoryTagReadingRepository>();
        return services;
    }

    public static IServiceCollection AddPostgresHistorianRepository(
        this IServiceCollection services,
        string connectionString)
    {
        ArgumentNullException.ThrowIfNull(services);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new ArgumentException("PostgreSQL connection string is required.", nameof(connectionString));
        }

        services.AddDbContext<HistorianDbContext>(options => options.UseNpgsql(connectionString));
        services.AddScoped<ITagReadingRepository, PostgresTagReadingRepository>();
        return services;
    }

    public static async Task MigrateHistorianDatabaseAsync(
        this IServiceProvider services,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(services);
        await using var scope = services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<HistorianDbContext>();
        await context.Database.MigrateAsync(cancellationToken).ConfigureAwait(false);
    }
}
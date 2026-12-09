using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ScadaLattice.Application.HMI.Interfaces;
using ScadaLattice.Infrastructure.HMI.Postgres;
using ScadaLattice.Infrastructure.HMI.Postgres.Repository;

namespace ScadaLattice.Infrastructure.HMI.Postgres.Configuration;

public static class HmiServiceCollectionExtensions
{
    public static IServiceCollection AddPostgresHmiRepository(
        this IServiceCollection services,
        string connectionString)
    {
        ArgumentNullException.ThrowIfNull(services);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new ArgumentException("PostgreSQL connection string is required.", nameof(connectionString));
        }

        services.AddDbContext<HmiDbContext>(options => options.UseNpgsql(connectionString));
        services.AddScoped<HmiRepository>();
        services.AddScoped<IHmiRepository>(provider => provider.GetRequiredService<HmiRepository>());
        services.AddScoped<IHmiUnitOfWork, HmiUnitOfWork>();
        return services;
    }

    public static async Task MigrateHmiDatabaseAsync(
        this IServiceProvider services,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(services);
        await using var scope = services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<HmiDbContext>();
        await context.Database.MigrateAsync(cancellationToken);
    }
}

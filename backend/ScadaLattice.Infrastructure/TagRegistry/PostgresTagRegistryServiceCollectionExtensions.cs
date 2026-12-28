using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ScadaLattice.Application.Tags;
using ScadaLattice.Domain.Tags;
using ScadaLattice.Infrastructure.ProjectRepository.Postgres;
using ScadaLattice.Infrastructure.TagRegistry.Postgres;

namespace ScadaLattice.Infrastructure.TagRegistry;

public static class PostgresTagRegistryServiceCollectionExtensions
{
    /// <summary>
    /// Registers the PostgreSQL tag registry under <see cref="ITagRegistry"/> and <see cref="ITagLookup"/> (one instance
    /// per scope), and <see cref="SimulatorTagRegistrar"/>. PostgreSQL branch only, after
    /// <c>AddPostgresProjectRepository</c>, whose connection and transaction it uses. It does not run migrations.
    /// </summary>
    /// <exception cref="InvalidOperationException">The PostgreSQL project repository is not registered yet.</exception>
    public static IServiceCollection AddPostgresTagRegistry(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        if (!services.Any(descriptor => descriptor.ServiceType == typeof(ProjectDbTransactionAccessor)))
        {
            throw new InvalidOperationException(
                "AddPostgresTagRegistry needs the project database. Call AddPostgresProjectRepository before it.");
        }

        services.AddScoped<ITagRegistry, PostgresTagRegistry>();
        services.AddScoped<ITagLookup>(provider => provider.GetRequiredService<ITagRegistry>());
        services.TryAddScoped<SimulatorTagRegistrar>();
        return services;
    }

    /// <summary>Applies the SC-04 migrations to the project database.</summary>
    public static async Task MigrateTagDatabaseAsync(
        this IServiceProvider services,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(services);
        await using var scope = services.CreateAsyncScope();
        var project = scope.ServiceProvider.GetRequiredService<ProjectDbTransactionAccessor>();
        await using var context = TagDbContext.On(project.Connection);
        await context.Database.MigrateAsync(cancellationToken).ConfigureAwait(false);
    }
}

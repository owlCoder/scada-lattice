using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ScadaLattice.Application.AccessControl;
using ScadaLattice.Domain.Project;
using ScadaLattice.Infrastructure.AccessControl;
using ScadaLattice.Infrastructure.ProjectRepository.InMemory;
using ScadaLattice.Infrastructure.ProjectRepository.Postgres;

namespace ScadaLattice.Infrastructure.ProjectRepository;

public static class ProjectRepositoryServiceCollectionExtensions
{
    public static IServiceCollection AddInMemoryProjectRepository(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddSingleton<InMemoryProjectStore>();
        services.AddSingleton<IProjectRepository, InMemoryProjectRepository>();
        services.AddSingleton<IUnitOfWork, InMemoryUnitOfWork>();
        services.AddSingleton<IProjectLookup, ProjectLookup>();
        services.AddSingleton<InMemoryProjectMembershipRepository>();
        services.AddSingleton<IProjectMembershipRepository>(sp => sp.GetRequiredService<InMemoryProjectMembershipRepository>());
        services.AddSingleton<IInMemoryTransactionParticipant>(sp => sp.GetRequiredService<InMemoryProjectMembershipRepository>());
        return services;
    }

    public static IServiceCollection AddPostgresProjectRepository(
        this IServiceCollection services,
        string connectionString)
    {
        ArgumentNullException.ThrowIfNull(services);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new ArgumentException("PostgreSQL connection string is required.", nameof(connectionString));
        }

        services.AddDbContext<ProjectDbContext>(options => options.UseNpgsql(connectionString));
        services.AddScoped<IProjectRepository, PostgresProjectRepository>();
        services.AddScoped<IUnitOfWork, PostgresUnitOfWork>();
        services.AddScoped<ProjectDbTransactionAccessor>();
        services.AddScoped<IProjectLookup, ProjectLookup>();
        services.AddScoped<IProjectMembershipRepository, PostgresProjectMembershipRepository>();
        return services;
    }

    public static async Task MigrateProjectDatabaseAsync(
        this IServiceProvider services,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(services);
        await using var scope = services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ProjectDbContext>();
        await context.Database.MigrateAsync(cancellationToken).ConfigureAwait(false);
    }
}

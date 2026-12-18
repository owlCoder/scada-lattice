using ScadaLattice.Infrastructure.AuditRepository;

namespace ScadaLattice.Adapters.Audit;

/// <summary>
/// Chooses the audit store from <c>Audit:Storage</c>, the same way <c>Projects:Storage</c> chooses the project store,
/// and registers the SC-09 project audit port on top of it.
/// </summary>
public static class AuditStorageServiceCollectionExtensions
{
    public const string StorageKey = "Audit:Storage";

    public static IServiceCollection AddAuditStorage(
        this IServiceCollection services,
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(environment);

        var storage = configuration[StorageKey]
            ?? (environment.IsDevelopment() ? "InMemory" : "Postgres");
        if (string.Equals(storage, "InMemory", StringComparison.OrdinalIgnoreCase))
        {
            if (!environment.IsDevelopment())
            {
                // Audit kept only in memory would be lost on restart, so it is not allowed outside Development.
                throw new InvalidOperationException("InMemory audit storage is supported only in Development.");
            }

            services.AddInMemoryAuditRepository();
        }
        else if (string.Equals(storage, "Postgres", StringComparison.OrdinalIgnoreCase))
        {
            // Audit may have its own database; without one it shares the project database
            // (its own migrations history table keeps the two apart), like AuditDbContextDesignTimeFactory.
            var connectionString = configuration.GetConnectionString("Audit")
                ?? configuration["SCADALATTICE_AUDIT_CONNECTION"]
                ?? configuration.GetConnectionString("Projects")
                ?? configuration["SCADALATTICE_PROJECTS_CONNECTION"];
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                throw new InvalidOperationException(
                    "Postgres audit storage requires ConnectionStrings:Audit, SCADALATTICE_AUDIT_CONNECTION, "
                    + "ConnectionStrings:Projects or SCADALATTICE_PROJECTS_CONNECTION.");
            }

            services.AddPostgresAuditRepository(connectionString);
        }
        else
        {
            throw new InvalidOperationException("Audit:Storage must be InMemory or Postgres.");
        }

        services.AddProjectAuditPort();
        services.AddCommandAuditPort();
        services.AddLifecycleAuditPort();
        return services;
    }
}

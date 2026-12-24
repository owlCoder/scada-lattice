using Microsoft.Extensions.DependencyInjection;
using ScadaLattice.Application.Projects;

namespace ScadaLattice.Infrastructure.AuditRepository;

public static class ProjectAuditPortServiceCollectionExtensions
{
    /// <summary>
    /// Registers the SC-09 adapter as the project audit port.
    /// Requires an <c>IAuditEventRepository</c> (AddInMemoryAuditRepository or AddPostgresAuditRepository).
    /// </summary>
    public static IServiceCollection AddProjectAuditPort(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddSingleton<IProjectAuditPort, ProjectAuditPortAdapter>();
        return services;
    }
}
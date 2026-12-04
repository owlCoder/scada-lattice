using Microsoft.Extensions.DependencyInjection;
using ScadaLattice.Domain.Audit;
using ScadaLattice.Infrastructure.AuditRepository.InMemory;

namespace ScadaLattice.Infrastructure.AuditRepository;

public static class AuditRepositoryServiceCollectionExtensions
{
    public static IServiceCollection AddInMemoryAuditRepository(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddSingleton<IAuditEventRepository, InMemoryAuditEventRepository>();
        return services;
    }
}

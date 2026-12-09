using Microsoft.Extensions.DependencyInjection;
using ScadaLattice.Domain.Datasets;
using ScadaLattice.Infrastructure.Datasets.InMemory;
using ScadaLattice.Infrastructure.ProjectRepository.InMemory;

namespace ScadaLattice.Infrastructure.Datasets;

public static class DatasetServiceCollectionExtensions
{
    /// <summary>
    /// Registers the in-memory dataset repository (SC-11). The store also takes part in the in-memory unit of work,
    /// so a failed import rolls back its dataset together with its tags.
    /// </summary>
    public static IServiceCollection AddInMemoryDatasetRepository(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddSingleton<InMemoryDatasetStore>();
        services.AddSingleton<IInMemoryTransactionParticipant>(provider => provider.GetRequiredService<InMemoryDatasetStore>());
        services.AddSingleton<IDatasetRepository, InMemoryDatasetRepository>();
        return services;
    }
}

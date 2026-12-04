using Microsoft.Extensions.DependencyInjection;
using ScadaLattice.Application.Simulators;
using ScadaLattice.Domain.Simulators;
using ScadaLattice.Infrastructure.ProjectRepository.InMemory;

namespace ScadaLattice.Infrastructure.SimulatorRegistry;

public static class SimulatorRegistryServiceCollectionExtensions
{
    /// <summary>
    /// Registers the in-memory instance store and the simulator catalog. The catalog is built from every
    /// <c>ISimulatorModelFactory</c> registered in the container, so the host adds a simulator with one line.
    /// </summary>
    public static IServiceCollection AddInMemorySimulatorRegistry(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
                services.AddSingleton<InMemorySimulatorInstanceRepository>();
        services.AddSingleton<ISimulatorInstanceRepository>(
            provider => provider.GetRequiredService<InMemorySimulatorInstanceRepository>());
        services.AddSingleton<IInMemoryTransactionParticipant>(
            provider => provider.GetRequiredService<InMemorySimulatorInstanceRepository>());
        services.AddSingleton<ISimulatorCatalog, SimulatorCatalog>();
        return services;
    }
}

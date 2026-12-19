using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ScadaLattice.Application.ProjectTransfer;
using ScadaLattice.Application.Simulators;
using ScadaLattice.Domain.Simulators;
using ScadaLattice.Infrastructure.ProjectRepository.InMemory;

namespace ScadaLattice.Infrastructure.SimulatorRegistry;

public static class SimulatorRegistryServiceCollectionExtensions
{
    /// <summary>
    /// Registers the in-memory instance store and the simulator catalog. The catalog is built from every
    /// <c>ISimulatorModelFactory</c> registered in the container, so the host adds a simulator with one line.
    /// The store joins the in-memory project unit of work, so a failed registration, removal, import or copy
    /// leaves no instance behind.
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
         // Stand-in until SC-09 registers its adapter for the port. TryAdd never replaces a real adapter.
        services.TryAddSingleton<ISimulatorAuditPort, DevelopmentSimulatorAudit>();
        return services;
    }

    /// <summary>
    /// Registers the "instances" section for project export, import and copy. Sections run in registration
    /// order: call this before <c>AddTagsConfigSection</c> (SC-04). An instance store must be registered first;
    /// today that is <see cref="AddInMemorySimulatorRegistry"/>. Registering the section twice has no effect.
    /// </summary>
    /// <exception cref="InvalidOperationException">No instance store is registered yet.</exception>
    public static IServiceCollection AddInstancesConfigSection(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        if (!services.Any(descriptor => descriptor.ServiceType == typeof(ISimulatorInstanceRepository)))
        {
            throw new InvalidOperationException(
                "AddInstancesConfigSection needs an instance store. Call AddInMemorySimulatorRegistry before it.");
        }

        services.TryAddEnumerable(ServiceDescriptor.Scoped<IProjectConfigSection, InstancesConfigSection>());
        return services;
    }
}